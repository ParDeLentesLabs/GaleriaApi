using System.Collections.Concurrent;
using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Application.Services.Auth;

/// <summary>
/// Recuerda unos segundos cada sesión para no ir a la base en cada pedido, y anota la actividad en memoria (la guarda como
/// mucho una vez por minuto). Es un singleton: al cerrar una sesión desde este mismo servidor se olvida al instante; con
/// otro servidor delante, el cierre tardaría a lo sumo <see cref="VigenciaDeLaConsulta"/>.
/// </summary>
public sealed class SesionCache(TimeProvider reloj)
{
    public static readonly TimeSpan VigenciaDeLaConsulta = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan CadaCuantoGuardarLaActividad = TimeSpan.FromSeconds(60);
    private const int EntradasParaPodar = 500;

    private sealed class Entrada
    {
        public SesionUsuario? Sesion { get; set; }
        public DateTime ConsultadaUtc { get; set; }
        public DateTime GuardadaUtc { get; set; }
    }

    private readonly ConcurrentDictionary<Guid, Entrada> _entradas = new();

    public async Task<(EstadoSesion Estado, SesionUsuario? Sesion)> ValidarAsync(
        Guid sesionId, ISesionUsuarioRepository sesiones, TimeSpan inactividad, bool cuentaActividad)
    {
        var ahora = reloj.GetUtcNow().UtcDateTime;
        _entradas.TryGetValue(sesionId, out var entrada);

        if (entrada is null || ahora - entrada.ConsultadaUtc >= VigenciaDeLaConsulta)
        {
            var sesion = await sesiones.ObtenerAsync(sesionId);

            // Lo que dice la base, antes de mirar la memoria: de ahí se cuenta cuándo toca volver a guardar la actividad.
            var guardada = sesion?.UltimaActividadUtc ?? ahora;
            if (entrada is not null && entrada.GuardadaUtc > guardada) guardada = entrada.GuardadaUtc;

            // La actividad en memoria puede ir unos segundos por delante de la que quedó guardada.
            if (sesion is not null && entrada?.Sesion is { } previa && previa.UltimaActividadUtc > sesion.UltimaActividadUtc)
            {
                sesion.UltimaActividadUtc = previa.UltimaActividadUtc;
            }

            entrada = new Entrada { Sesion = sesion, ConsultadaUtc = ahora, GuardadaUtc = guardada };
            _entradas[sesionId] = entrada;
            if (_entradas.Count > EntradasParaPodar) Podar(ahora);
        }

        var estado = ReglasSesion.Evaluar(entrada.Sesion, ahora, inactividad);
        if (estado == EstadoSesion.Vigente && cuentaActividad && entrada.Sesion is not null)
        {
            entrada.Sesion.UltimaActividadUtc = ahora;
            if (ahora - entrada.GuardadaUtc >= CadaCuantoGuardarLaActividad)
            {
                entrada.GuardadaUtc = ahora;
                await sesiones.TocarAsync(sesionId, ahora);
            }
        }

        return (estado, entrada.Sesion);
    }

    public void Olvidar(Guid sesionId) => _entradas.TryRemove(sesionId, out _);

    public void OlvidarDeUsuarios(IReadOnlyCollection<int> usuarioIds)
    {
        foreach (var par in _entradas)
        {
            if (par.Value.Sesion is { } s && usuarioIds.Contains(s.UsuarioId))
            {
                _entradas.TryRemove(par.Key, out _);
            }
        }
    }

    private void Podar(DateTime ahora)
    {
        foreach (var par in _entradas)
        {
            if (ahora - par.Value.ConsultadaUtc > TimeSpan.FromHours(1))
            {
                _entradas.TryRemove(par.Key, out _);
            }
        }
    }
}
