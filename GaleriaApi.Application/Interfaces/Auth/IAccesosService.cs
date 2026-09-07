using GaleriaApi.Application.Dtos.Auth;

namespace GaleriaApi.Application.Interfaces.Auth;

public interface IAccesosService
{
    Task<ApiResponse<List<RolAccesoDto>>> ListarRolesAsync();
    Task<ApiResponse<List<ModuloAccesoDto>>> ListarModulosCatalogoAsync();
    Task<ApiResponse<List<int>>> ListarModulosPorRolAsync(int rolId);
    Task<ApiResponse<string>> ReemplazarModulosPorRolAsync(int rolId, IReadOnlyCollection<int> moduloIds, int? actorUsuarioId = null);
    Task<ApiResponse<List<UsuarioDto>>> ListarUsuariosAsync();
    Task<ApiResponse<UsuarioDto>> CrearUsuarioAsync(CrearUsuarioAccesoRequestDto request, int? actorUsuarioId = null);
    Task<ApiResponse<string>> AsignarRolAUsuarioAsync(int usuarioId, int rolId, int? actorUsuarioId = null);
    Task<ApiResponse<string>> RevocarRolDeUsuarioAsync(int usuarioId, int rolId, int? actorUsuarioId = null);
    Task<ApiResponse<string>> ActualizarEstadoUsuarioAsync(int usuarioId, string estado, int? actorUsuarioId = null);
    Task<ApiResponse<UsuarioDto>> ActualizarUsuarioAsync(int usuarioId, ActualizarUsuarioRequestDto request, int? actorUsuarioId = null);
    Task<ApiResponse<PasswordRestablecidaDto>> RestablecerPasswordAsync(int usuarioId, string? password, int? actorUsuarioId = null);
    Task<ApiResponse<List<EmpresaDto>>> ListarGaleriasPorUsuarioAsync(int usuarioId);
    Task<ApiResponse<string>> ReemplazarGaleriasDeUsuarioAsync(int usuarioId, IReadOnlyCollection<int> empresaIds, int? actorUsuarioId = null);
    Task<ApiResponse<string>> AsignarGaleriaAUsuarioAsync(int usuarioId, int empresaId, int? actorUsuarioId = null);
    Task<ApiResponse<string>> RevocarGaleriaDeUsuarioAsync(int usuarioId, int empresaId, int? actorUsuarioId = null);
    Task<ApiResponse<List<EmpresaDto>>> ListarEmpresasActivasAsync();
    Task<ApiResponse<List<AuditoriaSeguridadDto>>> ListarAuditoriaAsync(int? actorUsuarioId = null, string? accion = null, DateTime? desdeUtc = null, DateTime? hastaUtc = null, int take = 100);
    Task<ApiResponse<List<RolMatrizDto>>> ObtenerMatrizModulosAsync();
}
