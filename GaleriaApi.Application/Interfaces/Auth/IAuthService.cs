using GaleriaApi.Application.Dtos.Auth;

namespace GaleriaApi.Application.Interfaces.Auth;

public interface IAuthService
{
    Task<LoginResponseDto> LoginAsync(LoginRequestDto request, string? ip = null);
    Task<LoginResponseDto> GoogleLoginAsync(GoogleLoginRequestDto request, string? ip = null);
    Task<LoginResponseDto> SelectEmpresaAsync(SelectEmpresaRequestDto request);

    /// <summary>Elige la galería: con el token de ingreso abre una sesión nueva; con uno de acceso cambia de galería en la misma.</summary>
    Task<LoginResponseDto> ConfirmarEmpresaAsync(ConfirmarEmpresaRequestDto request, ContextoDeSesion contexto);

    Task<ApiResponse<UsuarioDto>> GetUserProfileAsync(int usuarioId, int? empresaIdSeleccionada = null);
}
