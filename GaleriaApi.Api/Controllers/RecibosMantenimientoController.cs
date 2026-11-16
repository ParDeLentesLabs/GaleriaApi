using System.Security.Claims;
using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/recibos-mantenimiento")]
[Authorize(Policy = "AccessToken")]
// Recibos de Mantenimiento (FoxPro cuadro_x): el cuadro del mes y los avisos por tienda.
[Modulo(35)]
public sealed class RecibosMantenimientoController : ControllerBase
{
    private readonly IRecibosMantenimientoService _service;

    public RecibosMantenimientoController(IRecibosMantenimientoService service)
    {
        _service = service;
    }

    /// <summary>
    /// Cuadro del mes: por contrato, los cargos del mes por concepto, lo cargado antes, lo cobrado y
    /// lo que falta. Solo entran los contratos con cargo en el mes o con deuda anterior.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<CuadroMantenimientoDto>> ObtenerCuadro(
        [FromQuery] int mes,
        [FromQuery] int anno,
        CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var usuarioId)
            || !int.TryParse(User.FindFirst("empresa_id")?.Value, out var empresaId))
        {
            return Unauthorized();
        }

        try
        {
            return Ok(await _service.ObtenerCuadroAsync(usuarioId, empresaId, mes, anno, cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
