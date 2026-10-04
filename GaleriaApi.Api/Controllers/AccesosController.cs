using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Interfaces.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "GestionAccesos")]
public sealed class AccesosController : ControllerBase
{
    private readonly IAccesosService _accesosService;

    public AccesosController(IAccesosService accesosService)
    {
        _accesosService = accesosService;
    }

    [HttpGet("roles")]
    public async Task<ActionResult<ApiResponse<List<RolAccesoDto>>>> ListarRoles()
    {
        var response = await _accesosService.ListarRolesAsync();
        return response.Success ? Ok(response) : BadRequest(response);
    }

    [HttpGet("modulos/catalogo")]
    public async Task<ActionResult<ApiResponse<List<ModuloAccesoDto>>>> ListarModulosCatalogo()
    {
        var response = await _accesosService.ListarModulosCatalogoAsync();
        return response.Success ? Ok(response) : BadRequest(response);
    }

    [HttpGet("roles/modulos/matriz")]
    public async Task<ActionResult<ApiResponse<List<RolMatrizDto>>>> ObtenerMatrizModulos()
    {
        var response = await _accesosService.ObtenerMatrizModulosAsync();
        return response.Success ? Ok(response) : BadRequest(response);
    }

    [HttpGet("roles/{rolId:int}/modulos")]
    public async Task<ActionResult<ApiResponse<List<int>>>> ListarModulosPorRol(int rolId)
    {
        var response = await _accesosService.ListarModulosPorRolAsync(rolId);
        return response.Success ? Ok(response) : BadRequest(response);
    }

    [HttpPut("roles/{rolId:int}/modulos")]
    public async Task<ActionResult<ApiResponse<string>>> ReemplazarModulosPorRol(int rolId, [FromBody] ActualizarModulosRolRequestDto request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var response = await _accesosService.ReemplazarModulosPorRolAsync(rolId, request.ModuloIds, GetActorUsuarioId());
        return response.Success ? Ok(response) : BadRequest(response);
    }

    [HttpGet("usuarios")]
    public async Task<ActionResult<ApiResponse<List<UsuarioDto>>>> ListarUsuarios()
    {
        var response = await _accesosService.ListarUsuariosAsync();
        return response.Success ? Ok(response) : BadRequest(response);
    }

    [HttpPost("usuarios")]
    public async Task<ActionResult<ApiResponse<UsuarioDto>>> CrearUsuario([FromBody] CrearUsuarioAccesoRequestDto request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var response = await _accesosService.CrearUsuarioAsync(request, GetActorUsuarioId());
        if (!response.Success || response.Data is null)
        {
            return BadRequest(response);
        }

        return CreatedAtAction(nameof(ListarUsuarios), new { id = response.Data.UsuarioId }, response);
    }

    /// <summary>Corrige nombre, apellido, correo y telefono de un usuario.</summary>
    [HttpPut("usuarios/{usuarioId:int}")]
    public async Task<ActionResult<ApiResponse<UsuarioDto>>> ActualizarUsuario(
        int usuarioId, [FromBody] ActualizarUsuarioRequestDto request)
    {
        var resultado = await _accesosService.ActualizarUsuarioAsync(usuarioId, request, GetActorUsuarioId());
        return resultado.Success ? Ok(resultado) : BadRequest(resultado);
    }

    /// <summary>Restablece la contrasena. Sin cuerpo, el sistema genera una temporal.</summary>
    [HttpPost("usuarios/{usuarioId:int}/password")]
    public async Task<ActionResult<ApiResponse<PasswordRestablecidaDto>>> RestablecerPassword(
        int usuarioId, [FromBody] RestablecerPasswordRequestDto? request)
    {
        var resultado = await _accesosService.RestablecerPasswordAsync(usuarioId, request?.Password, GetActorUsuarioId());
        return resultado.Success ? Ok(resultado) : BadRequest(resultado);
    }

    [HttpPost("usuarios/{usuarioId:int}/roles/{rolId:int}")]
    public async Task<ActionResult<ApiResponse<string>>> AsignarRolAUsuario(int usuarioId, int rolId)
    {
        var response = await _accesosService.AsignarRolAUsuarioAsync(usuarioId, rolId, GetActorUsuarioId());
        return response.Success ? Ok(response) : BadRequest(response);
    }

    [HttpDelete("usuarios/{usuarioId:int}/roles/{rolId:int}")]
    public async Task<ActionResult<ApiResponse<string>>> RevocarRolDeUsuario(int usuarioId, int rolId)
    {
        var response = await _accesosService.RevocarRolDeUsuarioAsync(usuarioId, rolId, GetActorUsuarioId());
        return response.Success ? Ok(response) : BadRequest(response);
    }

    [HttpPut("usuarios/{usuarioId:int}/estado")]
    public async Task<ActionResult<ApiResponse<string>>> ActualizarEstadoUsuario(int usuarioId, [FromBody] ActualizarEstadoUsuarioRequestDto request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var response = await _accesosService.ActualizarEstadoUsuarioAsync(usuarioId, request.Estado, GetActorUsuarioId());
        return response.Success ? Ok(response) : BadRequest(response);
    }

    [HttpGet("usuarios/{usuarioId:int}/galerias")]
    public async Task<ActionResult<ApiResponse<List<EmpresaDto>>>> ListarGaleriasPorUsuario(int usuarioId)
    {
        var response = await _accesosService.ListarGaleriasPorUsuarioAsync(usuarioId);
        return response.Success ? Ok(response) : BadRequest(response);
    }

    [HttpPut("usuarios/{usuarioId:int}/galerias")]
    public async Task<ActionResult<ApiResponse<string>>> ReemplazarGaleriasDeUsuario(int usuarioId, [FromBody] ActualizarGaleriasUsuarioRequestDto request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var response = await _accesosService.ReemplazarGaleriasDeUsuarioAsync(usuarioId, request.EmpresaIds, GetActorUsuarioId());
        return response.Success ? Ok(response) : BadRequest(response);
    }

    [HttpPost("usuarios/{usuarioId:int}/galerias/{empresaId:int}")]
    public async Task<ActionResult<ApiResponse<string>>> AsignarGaleriaAUsuario(int usuarioId, int empresaId)
    {
        var response = await _accesosService.AsignarGaleriaAUsuarioAsync(usuarioId, empresaId, GetActorUsuarioId());
        return response.Success ? Ok(response) : BadRequest(response);
    }

    [HttpDelete("usuarios/{usuarioId:int}/galerias/{empresaId:int}")]
    public async Task<ActionResult<ApiResponse<string>>> RevocarGaleriaDeUsuario(int usuarioId, int empresaId)
    {
        var response = await _accesosService.RevocarGaleriaDeUsuarioAsync(usuarioId, empresaId, GetActorUsuarioId());
        return response.Success ? Ok(response) : BadRequest(response);
    }

    [HttpGet("empresas")]
    public async Task<ActionResult<ApiResponse<List<EmpresaDto>>>> ListarEmpresasActivas()
    {
        var response = await _accesosService.ListarEmpresasActivasAsync();
        return response.Success ? Ok(response) : BadRequest(response);
    }

    [HttpGet("auditoria")]
    public async Task<ActionResult<ApiResponse<List<AuditoriaSeguridadDto>>>> ListarAuditoria(
        [FromQuery] int? actorUsuarioId = null,
        [FromQuery] string? accion = null,
        [FromQuery] DateTime? desdeUtc = null,
        [FromQuery] DateTime? hastaUtc = null,
        [FromQuery] int take = 100)
    {
        // Sin tope, «take=1000000» traía la auditoría entera de una vez (B-21 del CODIGO 123).
        take = Math.Clamp(take, 1, 500);
        var response = await _accesosService.ListarAuditoriaAsync(actorUsuarioId, accion, desdeUtc, hastaUtc, take);
        return response.Success ? Ok(response) : BadRequest(response);
    }

    private int? GetActorUsuarioId()
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return int.TryParse(claim, out var actorUsuarioId) ? actorUsuarioId : null;
    }
}
