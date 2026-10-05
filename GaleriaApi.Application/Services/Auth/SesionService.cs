using GaleriaApi.Application.Interfaces.Auth;
using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Domain.Services;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Application.Services.Auth;

public sealed class SesionService : ISesionService
{
    private readonly ISesionUsuarioRepository _sesiones;
    private readonly SesionCache _cache;
    private readonly TimeProvider _reloj;

    public SesionService(ISesionUsuarioRepository sesiones, SesionCache cache, TimeProvider reloj, IConfiguration configuration)
    {
        _sesiones = sesiones;
        _cache = cache;
        _reloj = reloj;

        // Sesion:InactividadMinutos en la configuración; nunca menos de 5.
        var minutos = int.TryParse(configuration["Sesion:InactividadMinutos"], out var valor) && valor >= 5
            ? valor
            : ReglasSesion.MinutosDeInactividad;
        Inactividad = TimeSpan.FromMinutes(minutos);
    }

    public TimeSpan Inactividad { get; }

    public async Task<SesionUsuario> CrearAsync(int usuarioId, int? empresaId, DateTime expiraEnUtc, string? ip, string? navegador)
    {
        // En segundos enteros: la base guarda datetime2(0) y redondea, y el token tiene que vencer exactamente cuando la
        // sesión (cambiar de galería no lo alarga: F-02).
        var ahora = SinFraccion(_reloj.GetUtcNow().UtcDateTime);
        var sesion = new SesionUsuario
        {
            SesionId = Guid.NewGuid(),
            UsuarioId = usuarioId,
            EmpresaId = empresaId,
            InicioUtc = ahora,
            UltimaActividadUtc = ahora,
            ExpiraEnUtc = SinFraccion(expiraEnUtc),
            Ip = Recortar(ip, 64),
            Navegador = Recortar(navegador, 300),
        };
        await _sesiones.CrearAsync(sesion);
        return sesion;
    }

    public async Task<ResultadoSesion> ValidarAsync(Guid sesionId, int usuarioId, bool cuentaActividad)
    {
        var (estado, sesion) = await _cache.ValidarAsync(sesionId, _sesiones, Inactividad, cuentaActividad);

        // El token tiene que ser de la misma persona que la sesión.
        if (estado == EstadoSesion.Vigente && sesion is not null && sesion.UsuarioId != usuarioId)
        {
            estado = EstadoSesion.NoExiste;
            sesion = null;
        }

        if (estado == EstadoSesion.Vigente) return new ResultadoSesion(estado, sesion, null, null);

        var (codigo, mensaje) = ReglasSesion.Respuesta(estado, sesion?.MotivoCierre, Inactividad);
        return new ResultadoSesion(estado, sesion, codigo, mensaje);
    }

    public async Task CambiarGaleriaAsync(Guid sesionId, int empresaId)
    {
        await _sesiones.CambiarGaleriaAsync(sesionId, empresaId);
        _cache.Olvidar(sesionId);
    }

    public async Task CerrarAsync(Guid sesionId, string motivo)
    {
        await _sesiones.CerrarAsync(sesionId, motivo, _reloj.GetUtcNow().UtcDateTime);
        _cache.Olvidar(sesionId);
    }

    public async Task<int> CerrarDeUsuariosAsync(IReadOnlyCollection<int> usuarioIds, string motivo, Guid? excepto = null)
    {
        if (usuarioIds.Count == 0) return 0;
        var cerradas = await _sesiones.CerrarDeUsuariosAsync(usuarioIds, motivo, _reloj.GetUtcNow().UtcDateTime, excepto);
        _cache.OlvidarDeUsuarios(usuarioIds);
        return cerradas;
    }

    public Task<List<SesionActiva>> ListarActivasAsync()
        => _sesiones.ListarActivasAsync(_reloj.GetUtcNow().UtcDateTime, Inactividad);

    private static DateTime SinFraccion(DateTime valor) => new(valor.Ticks - valor.Ticks % TimeSpan.TicksPerSecond, valor.Kind);

    private static string? Recortar(string? texto, int largo)
    {
        var limpio = texto?.Trim();
        if (string.IsNullOrEmpty(limpio)) return null;
        return limpio.Length <= largo ? limpio : limpio[..largo];
    }
}
