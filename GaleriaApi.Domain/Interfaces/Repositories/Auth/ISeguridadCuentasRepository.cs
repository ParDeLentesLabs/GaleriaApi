using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Domain.Interfaces.Repositories.Auth;

/// <summary>El estado de bloqueo con la versión de la fila, para guardar solo si nadie la cambió mientras tanto.</summary>
public sealed record BloqueoGuardado(EstadoBloqueo Estado, byte[] Version);

/// <summary>Lo que Accesos muestra de cada cuenta: si está bloqueada y cuándo ingresó por última vez.</summary>
public sealed record InfoSeguridadUsuario(EstadoBloqueo Bloqueo, DateTime? UltimoIngresoUtc);

/// <summary>
/// Intentos fallidos y bloqueo de las cuentas (columnas de dbo.Usuario que los procedimientos de usuarios no devuelven,
/// por eso se leen y se escriben aparte).
/// </summary>
public interface IBloqueoIngresoRepository
{
    Task<BloqueoGuardado?> ObtenerAsync(int usuarioId);

    /// <summary>Guarda el estado nuevo solo si la fila sigue en la versión leída. false = otro cambio llegó antes: reintentar.</summary>
    Task<bool> GuardarAsync(int usuarioId, EstadoBloqueo nuevo, byte[] version);

    /// <summary>Deja la cuenta sin fallos ni bloqueos (ingreso correcto o desbloqueo). false = no había nada que reiniciar.</summary>
    Task<bool> ReiniciarAsync(int usuarioId);

    Task<Dictionary<int, InfoSeguridadUsuario>> ListarAsync();

    Task RegistrarIngresoAsync(int usuarioId);
}

/// <summary>Sesiones de trabajo abiertas con un token de acceso (dbo.SesionUsuario).</summary>
public interface ISesionUsuarioRepository
{
    Task CrearAsync(SesionUsuario sesion);
    Task<SesionUsuario?> ObtenerAsync(Guid sesionId);
    Task TocarAsync(Guid sesionId, DateTime ahoraUtc);
    Task CambiarGaleriaAsync(Guid sesionId, int empresaId);
    Task<bool> CerrarAsync(Guid sesionId, string motivo, DateTime ahoraUtc);

    /// <summary>Cierra las sesiones abiertas de esas personas (menos <paramref name="excepto"/>). Devuelve cuántas cerró.</summary>
    Task<int> CerrarDeUsuariosAsync(IReadOnlyCollection<int> usuarioIds, string motivo, DateTime ahoraUtc, Guid? excepto);

    Task<List<SesionActiva>> ListarActivasAsync(DateTime ahoraUtc, TimeSpan inactividad);
}

/// <summary>Avisos para los SuperAdmin (dbo.AvisoSeguridad).</summary>
public interface IAvisoSeguridadRepository
{
    Task CrearAsync(string tipo, int? usuarioId, string titulo, string? detalle);
    Task<List<AvisoSeguridad>> ListarPendientesAsync(int tomar);
    Task<bool> AtenderAsync(int avisoId, int? atendidoPor);

    /// <summary>Marca como atendidos todos los avisos pendientes de ese tipo para esa cuenta.</summary>
    Task<int> AtenderDeUsuarioAsync(int usuarioId, string tipo, int? atendidoPor);
}

/// <summary>Consultas que necesita Accesos para aplicar el tope de SuperAdmin y el alcance de cada administrador.</summary>
public interface IControlAccesosRepository
{
    /// <summary>Cuentas SuperAdmin (por la marca o por el rol) que no están eliminadas; con <paramref name="soloActivas"/>, las «Activo».</summary>
    Task<int> ContarSuperAdminsAsync(bool soloActivas);

    /// <summary>Todos los usuarios que son SuperAdmin, por la marca o por el rol, en cualquier estado.</summary>
    Task<HashSet<int>> ListarIdsSuperAdminAsync();

    Task<List<int>> ListarUsuarioIdsPorRolAsync(int rolId);

    /// <summary>Usuarios que tienen asignada al menos una de esas galerías.</summary>
    Task<HashSet<int>> ListarUsuarioIdsDeGaleriasAsync(IReadOnlyCollection<int> empresaIds);
}
