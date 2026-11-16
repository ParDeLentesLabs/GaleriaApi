using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

/// <summary>
/// Tablero de inicio. Lo ve cualquier usuario con sesión, pero cada sección sale solo si su rol
/// tiene el módulo que la respalda (el servicio lo decide con el claim «modulos»).
/// </summary>
[ApiController]
[Route("api/inicio")]
[Authorize(Policy = "AccessToken")]
[AccesoLibre]
public sealed class InicioController : ControllerBase
{
    private readonly IInicioService _service;

    public InicioController(IInicioService service) => _service = service;

    [HttpGet("resumen")]
    public async Task<ActionResult<InicioResumenDto>> Resumen(CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirst("empresa_id")?.Value, out var empresaId)) return Unauthorized();

        var superAdmin = User.HasClaim("is_superadmin", "true") || User.IsInRole("SuperAdmin");
        var modulos = SeccionesInicio.Leer(User.FindFirst("modulos")?.Value);
        return Ok(await _service.ObtenerResumenAsync(empresaId, modulos, superAdmin, ct));
    }
}
