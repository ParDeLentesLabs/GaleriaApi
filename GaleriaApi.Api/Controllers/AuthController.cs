using GaleriaApi.Api.Authorization;
using System.Security.Claims;
using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Interfaces.Auth;
using GaleriaApi.Domain.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
// Iniciar sesion y elegir galeria.
[AccesoLibre]
// Ya no hay registro anónimo (/api/auth/register): los usuarios los crea la administración en Accesos.
// Tampoco hay cambio de clave por cuenta propia: la clave la pone y la cambia solo la administración (M-10 y S-19).
public sealed class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly ISesionService _sesiones;

    public AuthController(IAuthService authService, ISesionService sesiones)
    {
        _authService = authService;
        _sesiones = sesiones;
    }

    // Detrás de nginx la IP real llega por X-Forwarded-For (ver UseForwardedHeaders en Program.cs).
    private string? IpCliente()
    {
        var ip = HttpContext.Connection.RemoteIpAddress;
        if (ip is null) return null;
        return (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString();
    }

    private Guid? SesionDelToken() => Guid.TryParse(User.FindFirst("sid")?.Value, out var sid) ? sid : null;

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("ingreso")]
    public async Task<ActionResult<LoginResponseDto>> Login([FromBody] LoginRequestDto request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var response = await _authService.LoginAsync(request, IpCliente());
        return response.Success ? Ok(response) : Unauthorized(response);
    }

    [HttpPost("google")]
    [AllowAnonymous]
    [EnableRateLimiting("ingreso")]
    public async Task<ActionResult<LoginResponseDto>> GoogleLogin([FromBody] GoogleLoginRequestDto request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var response = await _authService.GoogleLoginAsync(request, IpCliente());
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

    /// <summary>
    /// Elige la galería. Con el token de ingreso abre la sesión de trabajo; con un token de acceso cambia de galería en esa
    /// misma sesión, con el mismo límite de duración (antes entregaba otro token de 12 horas: F-02).
    /// </summary>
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

        var contexto = new ContextoDeSesion(SesionDelToken(), IpCliente(), Request.Headers.UserAgent.ToString());
        var response = await _authService.ConfirmarEmpresaAsync(request, contexto);
        return response.Success ? Ok(response) : Unauthorized(response);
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

    /// <summary>Cierra la sesión de este token: sigue sin servir aunque alguien lo haya copiado.</summary>
    [HttpPost("salir")]
    [Authorize(Policy = "AccessToken")]
    public async Task<IActionResult> Salir()
    {
        if (SesionDelToken() is { } sesionId)
        {
            await _sesiones.CerrarAsync(sesionId, MotivosCierreSesion.Salio);
        }

        return Ok(new { success = true });
    }

    /// <summary>
    /// «Sigo aquí»: la pantalla lo manda cuando la persona está trabajando sin hacer pedidos (llenando un formulario largo)
    /// para que la sesión no se cierre por inactividad. Responde cuánto le queda a la sesión.
    /// </summary>
    [HttpPost("latido")]
    [Authorize(Policy = "AccessToken")]
    public async Task<ActionResult<LatidoDto>> Latido()
    {
        if (SesionDelToken() is not { } sesionId
            || !int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var usuarioId))
        {
            return Unauthorized(new { message = "La sesión terminó: vuelva a ingresar.", codigo = "SESION_INVALIDA" });
        }

        var resultado = await _sesiones.ValidarAsync(sesionId, usuarioId, cuentaActividad: true);
        if (!resultado.Vigente || resultado.Sesion is null)
        {
            return Unauthorized(new { message = resultado.Mensaje, codigo = resultado.Codigo });
        }

        return Ok(new LatidoDto
        {
            ExpiraEn = resultado.Sesion.ExpiraEnUtc,
            InactividadMinutos = _sesiones.MinutosDeInactividadParaLaPantalla,
        });
    }
}
