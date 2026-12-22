using GaleriaApi.Application.Dtos.Auth;

namespace GaleriaApi.Application.Interfaces.Auth;

/// <summary>
/// Accesos: usuarios, roles, galerías y seguridad de las cuentas. Todo lo que cambia a alguien recibe al
/// <see cref="ActorAccesos"/> que lo pide: un SuperAdmin puede con todos; un administrador de galería, solo con los
/// usuarios de sus galerías (nunca un SuperAdmin ni él mismo).
/// </summary>
public interface IAccesosService
{
    // Solo SuperAdmin: configuración de roles y auditoría.
    Task<ApiResponse<List<RolAccesoDto>>> ListarRolesAsync();
    Task<ApiResponse<List<ModuloAccesoDto>>> ListarModulosCatalogoAsync();
    Task<ApiResponse<List<int>>> ListarModulosPorRolAsync(int rolId);
    Task<ApiResponse<string>> ReemplazarModulosPorRolAsync(int rolId, IReadOnlyCollection<int> moduloIds, ActorAccesos actor);
    Task<ApiResponse<List<RolMatrizDto>>> ObtenerMatrizModulosAsync();
    Task<ApiResponse<List<AuditoriaSeguridadDto>>> ListarAuditoriaAsync(int? actorUsuarioId = null, string? accion = null, DateTime? desdeUtc = null, DateTime? hastaUtc = null, int take = 100);

    // Usuarios: SuperAdmin y administradores de galería, cada uno con su alcance.
    Task<ApiResponse<List<RolAccesoDto>>> ListarRolesAsignablesAsync(ActorAccesos actor);
    Task<ApiResponse<List<UsuarioDto>>> ListarUsuariosAsync(ActorAccesos actor);
    Task<ApiResponse<UsuarioDto>> CrearUsuarioAsync(CrearUsuarioAccesoRequestDto request, ActorAccesos actor);
    Task<ApiResponse<string>> AsignarRolAUsuarioAsync(int usuarioId, int rolId, ActorAccesos actor);
    Task<ApiResponse<string>> RevocarRolDeUsuarioAsync(int usuarioId, int rolId, ActorAccesos actor);
    Task<ApiResponse<string>> ActualizarEstadoUsuarioAsync(int usuarioId, string estado, ActorAccesos actor);
    Task<ApiResponse<UsuarioDto>> ActualizarUsuarioAsync(int usuarioId, ActualizarUsuarioRequestDto request, ActorAccesos actor);

    /// <summary>La clave de un usuario solo la cambia la administración: nadie se la cambia a sí mismo (M-10, S-19).</summary>
    Task<ApiResponse<PasswordRestablecidaDto>> RestablecerPasswordAsync(int usuarioId, string? password, ActorAccesos actor);

    Task<ApiResponse<List<EmpresaDto>>> ListarGaleriasPorUsuarioAsync(int usuarioId, ActorAccesos actor);

    /// <summary>Los cambios de accesos de una persona (clave, rol, estado, galerías, sesiones): quién y cuándo (S-33).</summary>
    Task<ApiResponse<List<AuditoriaSeguridadDto>>> ListarHistorialDeUsuarioAsync(int usuarioId, ActorAccesos actor);
    Task<ApiResponse<string>> ReemplazarGaleriasDeUsuarioAsync(int usuarioId, IReadOnlyCollection<int> empresaIds, ActorAccesos actor);
    Task<ApiResponse<string>> AsignarGaleriaAUsuarioAsync(int usuarioId, int empresaId, ActorAccesos actor);
    Task<ApiResponse<string>> RevocarGaleriaDeUsuarioAsync(int usuarioId, int empresaId, ActorAccesos actor);
    Task<ApiResponse<List<EmpresaDto>>> ListarEmpresasActivasAsync(ActorAccesos actor);
    Task<ApiResponse<string>> CerrarSesionesDeUsuarioAsync(int usuarioId, ActorAccesos actor);

    // Solo SuperAdmin: cuentas bloqueadas, avisos y sesiones abiertas.
    Task<ApiResponse<string>> DesbloquearUsuarioAsync(int usuarioId, ActorAccesos actor);
    Task<ApiResponse<List<AvisoSeguridadDto>>> ListarAvisosAsync();
    Task<ApiResponse<string>> AtenderAvisoAsync(int avisoId, ActorAccesos actor);
    Task<ApiResponse<List<SesionActivaDto>>> ListarSesionesAsync();
    Task<ApiResponse<string>> CerrarSesionAsync(Guid sesionId, ActorAccesos actor);
}
