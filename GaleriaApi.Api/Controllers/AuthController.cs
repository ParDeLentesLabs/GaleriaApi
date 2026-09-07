using GaleriaApi.Api.Authorization;
using System.Security.Claims;
using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Interfaces.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
// Iniciar sesion y elegir galeria.
[AccesoLibre]
public sealed class AuthController : ControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService)
    {
        _authService = authService;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponseDto>> Login([FromBody] LoginRequestDto request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var response = await _authService.LoginAsync(request);
        return response.Success ? Ok(response) : Unauthorized(response);
    }

    [HttpPost("google")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponseDto>> GoogleLogin([FromBody] GoogleLoginRequestDto request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var response = await _authService.GoogleLoginAsync(request);
        return response.Success ? Ok(response) : Unauthorized(response);
    }

    [HttpPost("select-empresa")]
    [Authorize(Policy = "PreAuthOrAccessToken")]
    public async Task<ActionResult<LoginResponseDto>> SelectEmpresa()
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !int.TryParse(userIdClaim, out var usuarioId))
        {
            return Unauthorized();
        }

        var request = new SelectEmpresaRequestDto { UsuarioId = usuarioId };

        var response = await _authService.SelectEmpresaAsync(request);
        return response.Success ? Ok(response) : Unauthorized(response);
    }

    [HttpPost("confirmar-empresa")]
    [Authorize(Policy = "PreAuthOrAccessToken")]
    public async Task<ActionResult<LoginResponseDto>> ConfirmarEmpresa([FromBody] ConfirmarEmpresaRequestDto request)
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !int.TryParse(userIdClaim, out var usuarioId))
        {
            return Unauthorized();
        }

        request.UsuarioId = usuarioId;
        ModelState.Clear();

        if (!TryValidateModel(request))
        {
            return BadRequest(ModelState);
        }

        var response = await _authService.ConfirmarEmpresaAsync(request);
        return response.Success ? Ok(response) : Unauthorized(response);
    }

    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<UsuarioDto>>> Register([FromBody] RegisterRequestDto request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var response = await _authService.RegisterAsync(request);
        if (!response.Success)
        {
            return BadRequest(response);
        }

        return CreatedAtAction(nameof(GetProfile), new { id = response.Data!.UsuarioId }, response);
    }

    [HttpGet("profile")]
    [Authorize(Policy = "AccessToken")]
    public async Task<ActionResult<ApiResponse<UsuarioDto>>> GetProfile()
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !int.TryParse(userIdClaim, out var usuarioId))
        {
            return Unauthorized(ApiResponse<UsuarioDto>.ErrorResponse("Token invalido"));
        }

        int? empresaIdSeleccionada = null;
        var empresaIdClaim = User.FindFirst("empresa_id")?.Value;
        if (!string.IsNullOrWhiteSpace(empresaIdClaim) && int.TryParse(empresaIdClaim, out var empresaId))
        {
            empresaIdSeleccionada = empresaId;
        }

        var response = await _authService.GetUserProfileAsync(usuarioId, empresaIdSeleccionada);
        return response.Success ? Ok(response) : NotFound(response);
    }

    /// <summary>El usuario cambia su propia contrasena indicando la actual.</summary>
    [HttpPost("cambiar-password")]
    [Authorize(Policy = "AccessToken")]
    public async Task<ActionResult<ApiResponse<string>>> CambiarPassword([FromBody] CambiarPasswordRequestDto request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !int.TryParse(userIdClaim, out var usuarioId))
        {
            return Unauthorized(ApiResponse<string>.ErrorResponse("Token invalido"));
        }

        var response = await _authService.CambiarPasswordAsync(usuarioId, request);
        return response.Success ? Ok(response) : BadRequest(response);
    }

    [HttpGet("verify")]
    [Authorize(Policy = "AccessToken")]
    public IActionResult VerifyToken()
    {
        var userName = User.FindFirst(ClaimTypes.Name)?.Value;
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        return Ok(new
        {
            authenticated = true,
            userId,
            userName,
            message = "Token valido"
        });
    }
}
