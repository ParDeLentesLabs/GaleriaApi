using GaleriaApi.Application.Dtos.Auth;

namespace GaleriaApi.Application.Interfaces.Auth;

public interface IAuthService
{
    Task<LoginResponseDto> LoginAsync(LoginRequestDto request);
    Task<LoginResponseDto> GoogleLoginAsync(GoogleLoginRequestDto request);
    Task<LoginResponseDto> SelectEmpresaAsync(SelectEmpresaRequestDto request);
    Task<LoginResponseDto> ConfirmarEmpresaAsync(ConfirmarEmpresaRequestDto request);
    Task<ApiResponse<UsuarioDto>> RegisterAsync(RegisterRequestDto request);
    Task<ApiResponse<UsuarioDto>> GetUserProfileAsync(int usuarioId, int? empresaIdSeleccionada = null);
    Task<ApiResponse<string>> CambiarPasswordAsync(int usuarioId, CambiarPasswordRequestDto request);
}
