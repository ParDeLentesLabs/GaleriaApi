using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Interfaces.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

/// <summary>
/// Accesos que solo toca el administrador supremo (SuperAdmin): roles y su matriz de módulos, auditoría, cuentas
/// bloqueadas, avisos y sesiones abiertas. La gestión de usuarios, que también hacen los administradores de galería, está en
/// <see cref="UsuariosAccesosController"/>. <c>GET api/accesos/roles</c> se queda aquí a propósito: el monitor de seguridad
/// lo usa en nginx para comprobar que quien entra es SuperAdmin.
/// </summary>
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
    public async Task<ActionResult> ListarRoles()
        => this.Resultado(await _accesosService.ListarRolesAsync());

    [HttpGet("modulos/catalogo")]
    public async Task<ActionResult> ListarModulosCatalogo()
        => this.Resultado(await _accesosService.ListarModulosCatalogoAsync());

    [HttpGet("roles/modulos/matriz")]
    public async Task<ActionResult> ObtenerMatrizModulos()
        => this.Resultado(await _accesosService.ObtenerMatrizModulosAsync());

    [HttpGet("roles/{rolId:int}/modulos")]
    public async Task<ActionResult> ListarModulosPorRol(int rolId)
        => this.Resultado(await _accesosService.ListarModulosPorRolAsync(rolId));

    [HttpPut("roles/{rolId:int}/modulos")]
    public async Task<ActionResult> ReemplazarModulosPorRol(int rolId, [FromBody] ActualizarModulosRolRequestDto request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        return this.Resultado(await _accesosService.ReemplazarModulosPorRolAsync(rolId, request.ModuloIds, ActorDeAccesos.Desde(User)));
    }

    [HttpGet("auditoria")]
    public async Task<ActionResult> ListarAuditoria(
        [FromQuery] int? actorUsuarioId = null,
        [FromQuery] string? accion = null,
        [FromQuery] DateTime? desdeUtc = null,
        [FromQuery] DateTime? hastaUtc = null,
        [FromQuery] int take = 100)
    {
        // Sin tope, «take=1000000» traía la auditoría entera de una vez (B-21 del CODIGO 123).
        take = Math.Clamp(take, 1, 500);
        return this.Resultado(await _accesosService.ListarAuditoriaAsync(actorUsuarioId, accion, desdeUtc, hastaUtc, take));
    }

    /// <summary>Cuentas bloqueadas por intentos fallidos y otros avisos que esperan a un SuperAdmin.</summary>
    [HttpGet("avisos")]
    public async Task<ActionResult> ListarAvisos()
        => this.Resultado(await _accesosService.ListarAvisosAsync());

    [HttpPost("avisos/{avisoId:int}/atender")]
    public async Task<ActionResult> AtenderAviso(int avisoId)
        => this.Resultado(await _accesosService.AtenderAvisoAsync(avisoId, ActorDeAccesos.Desde(User)));

    /// <summary>Deja la cuenta sin fallos ni bloqueos: ya puede ingresar con su clave.</summary>
    [HttpPost("usuarios/{usuarioId:int}/desbloquear")]
    public async Task<ActionResult> DesbloquearUsuario(int usuarioId)
        => this.Resultado(await _accesosService.DesbloquearUsuarioAsync(usuarioId, ActorDeAccesos.Desde(User)));

    [HttpGet("sesiones")]
    public async Task<ActionResult> ListarSesiones()
        => this.Resultado(await _accesosService.ListarSesionesAsync());

    [HttpPost("sesiones/{sesionId:guid}/cerrar")]
    public async Task<ActionResult> CerrarSesion(Guid sesionId)
        => this.Resultado(await _accesosService.CerrarSesionAsync(sesionId, ActorDeAccesos.Desde(User)));
}
