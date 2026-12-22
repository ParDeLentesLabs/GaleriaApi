using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Interfaces.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

/// <summary>
/// Gestión de usuarios de Accesos. La hacen los SuperAdmin (con todos) y los administradores de galería (AdminGaleria, solo
/// con los usuarios de sus galerías y nunca con un SuperAdmin ni con ellos mismos): el servicio decide el alcance de cada
/// uno. La política exige el rol; por eso va fuera del control por módulos.
/// </summary>
[ApiController]
[Route("api/accesos")]
[Authorize(Policy = "GestionUsuarios")]
[AccesoLibre]
public sealed class UsuariosAccesosController : ControllerBase
{
    private readonly IAccesosService _accesosService;

    public UsuariosAccesosController(IAccesosService accesosService)
    {
        _accesosService = accesosService;
    }

    private ActorAccesos Actor => ActorDeAccesos.Desde(User);

    /// <summary>Los roles que se pueden dar: los activos (un administrador de galería no ve el de SuperAdmin).</summary>
    [HttpGet("roles-asignables")]
    public async Task<ActionResult> ListarRolesAsignables()
        => this.Resultado(await _accesosService.ListarRolesAsignablesAsync(Actor));

    [HttpGet("usuarios")]
    public async Task<ActionResult> ListarUsuarios()
        => this.Resultado(await _accesosService.ListarUsuariosAsync(Actor));

    [HttpPost("usuarios")]
    public async Task<ActionResult> CrearUsuario([FromBody] CrearUsuarioAccesoRequestDto request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var response = await _accesosService.CrearUsuarioAsync(request, Actor);
        if (!response.Success || response.Data is null)
        {
            return this.Resultado(response);
        }

        return CreatedAtAction(nameof(ListarUsuarios), new { id = response.Data.UsuarioId }, response);
    }

    /// <summary>Corrige nombre, apellido, correo y telefono de un usuario.</summary>
    [HttpPut("usuarios/{usuarioId:int}")]
    public async Task<ActionResult> ActualizarUsuario(int usuarioId, [FromBody] ActualizarUsuarioRequestDto request)
        => this.Resultado(await _accesosService.ActualizarUsuarioAsync(usuarioId, request, Actor));

    /// <summary>
    /// La clave de un usuario solo la pone la administración. Sin cuerpo, el sistema genera una temporal que se muestra una
    /// sola vez para entregársela a la persona en privado.
    /// </summary>
    [HttpPost("usuarios/{usuarioId:int}/password")]
    public async Task<ActionResult> RestablecerPassword(int usuarioId, [FromBody] RestablecerPasswordRequestDto? request)
        => this.Resultado(await _accesosService.RestablecerPasswordAsync(usuarioId, request?.Password, Actor));

    [HttpPost("usuarios/{usuarioId:int}/roles/{rolId:int}")]
    public async Task<ActionResult> AsignarRolAUsuario(int usuarioId, int rolId)
        => this.Resultado(await _accesosService.AsignarRolAUsuarioAsync(usuarioId, rolId, Actor));

    [HttpDelete("usuarios/{usuarioId:int}/roles/{rolId:int}")]
    public async Task<ActionResult> RevocarRolDeUsuario(int usuarioId, int rolId)
        => this.Resultado(await _accesosService.RevocarRolDeUsuarioAsync(usuarioId, rolId, Actor));

    [HttpPut("usuarios/{usuarioId:int}/estado")]
    public async Task<ActionResult> ActualizarEstadoUsuario(int usuarioId, [FromBody] ActualizarEstadoUsuarioRequestDto request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        return this.Resultado(await _accesosService.ActualizarEstadoUsuarioAsync(usuarioId, request.Estado, Actor));
    }

    /// <summary>Los cambios de accesos de esa persona (S-33): el administrador de su galería ve quién hizo qué y cuándo.</summary>
    [HttpGet("usuarios/{usuarioId:int}/historial")]
    public async Task<ActionResult> ListarHistorialDeUsuario(int usuarioId)
        => this.Resultado(await _accesosService.ListarHistorialDeUsuarioAsync(usuarioId, Actor));

    [HttpGet("usuarios/{usuarioId:int}/galerias")]
    public async Task<ActionResult> ListarGaleriasPorUsuario(int usuarioId)
        => this.Resultado(await _accesosService.ListarGaleriasPorUsuarioAsync(usuarioId, Actor));

    [HttpPut("usuarios/{usuarioId:int}/galerias")]
    public async Task<ActionResult> ReemplazarGaleriasDeUsuario(int usuarioId, [FromBody] ActualizarGaleriasUsuarioRequestDto request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        return this.Resultado(await _accesosService.ReemplazarGaleriasDeUsuarioAsync(usuarioId, request.EmpresaIds, Actor));
    }

    [HttpPost("usuarios/{usuarioId:int}/galerias/{empresaId:int}")]
    public async Task<ActionResult> AsignarGaleriaAUsuario(int usuarioId, int empresaId)
        => this.Resultado(await _accesosService.AsignarGaleriaAUsuarioAsync(usuarioId, empresaId, Actor));

    [HttpDelete("usuarios/{usuarioId:int}/galerias/{empresaId:int}")]
    public async Task<ActionResult> RevocarGaleriaDeUsuario(int usuarioId, int empresaId)
        => this.Resultado(await _accesosService.RevocarGaleriaDeUsuarioAsync(usuarioId, empresaId, Actor));

    /// <summary>Las galerías activas que quien pide puede dar: todas para un SuperAdmin; las suyas, para un administrador.</summary>
    [HttpGet("empresas")]
    public async Task<ActionResult> ListarEmpresasActivas()
        => this.Resultado(await _accesosService.ListarEmpresasActivasAsync(Actor));

    /// <summary>Cierra las sesiones abiertas de una persona: tiene que volver a ingresar.</summary>
    [HttpPost("usuarios/{usuarioId:int}/cerrar-sesiones")]
    public async Task<ActionResult> CerrarSesionesDeUsuario(int usuarioId)
        => this.Resultado(await _accesosService.CerrarSesionesDeUsuarioAsync(usuarioId, Actor));
}
