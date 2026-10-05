using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Application.Interfaces.Auth;

/// <summary>Resultado de comprobar una sesión: si sirve y, si no, el código y el texto para la pantalla.</summary>
public sealed record ResultadoSesion(EstadoSesion Estado, SesionUsuario? Sesion, string? Codigo, string? Mensaje)
{
    public bool Vigente => Estado == EstadoSesion.Vigente;
}

/// <summary>
/// Las sesiones de trabajo (S-11 y F-02): nacen al elegir galería, se comprueban en cada pedido, se cierran al salir, por
/// inactividad, al llegar a su límite o cuando la administración cambia algo de esa persona.
/// </summary>
public interface ISesionService
{
    /// <summary>Tiempo sin usar el sistema tras el cual una sesión se cierra sola.</summary>
    TimeSpan Inactividad { get; }

    Task<SesionUsuario> CrearAsync(int usuarioId, int? empresaId, DateTime expiraEnUtc, string? ip, string? navegador);

    /// <summary>Comprueba la sesión de un token. Con <paramref name="cuentaActividad"/> el pedido cuenta como uso.</summary>
    Task<ResultadoSesion> ValidarAsync(Guid sesionId, int usuarioId, bool cuentaActividad);

    Task CambiarGaleriaAsync(Guid sesionId, int empresaId);
    Task CerrarAsync(Guid sesionId, string motivo);

    /// <summary>Cierra las sesiones abiertas de esas personas, menos <paramref name="excepto"/>. Devuelve cuántas cerró.</summary>
    Task<int> CerrarDeUsuariosAsync(IReadOnlyCollection<int> usuarioIds, string motivo, Guid? excepto = null);

    Task<List<SesionActiva>> ListarActivasAsync();
}
