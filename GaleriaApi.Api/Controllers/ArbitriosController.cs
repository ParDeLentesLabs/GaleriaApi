using System.Security.Claims;
using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

/// <summary>
/// Arbitrios: lo que la administración paga a la municipalidad por cada tienda. Factor por m² con
/// su histórico, cálculo para todas las tiendas del catálogo y guardados del período con la foto
/// de cada tienda. No crea deudas a los inquilinos.
/// </summary>
[ApiController]
[Route("api/arbitrios")]
[Authorize(Policy = "AccessToken")]
[Modulo(28)]
public sealed class ArbitriosController : ControllerBase
{
    private readonly IArbitrioService _service;

    public ArbitriosController(IArbitrioService service)
    {
        _service = service;
    }

    /// <summary>Histórico de factores, del más reciente al más antiguo. El primero es el vigente.</summary>
    [HttpGet("factor/historial")]
    public async Task<ActionResult<IReadOnlyList<ArbitrioFactorDto>>> HistorialFactor(CancellationToken ct)
    {
        if (!TryGetContext(out _, out var empresaId, out var error)) return error;
        return Ok(await _service.ListarFactoresAsync(empresaId, ct));
    }

    /// <summary>Registra un factor nuevo; el anterior queda en el histórico.</summary>
    [HttpPost("factor")]
    public async Task<ActionResult<ArbitrioFactorDto>> CambiarFactor(
        [FromBody] CambiarFactorArbitrioDto dto, CancellationToken ct)
    {
        if (!TryGetContext(out _, out var empresaId, out var error)) return error;
        try
        {
            return Ok(await _service.CambiarFactorAsync(empresaId, Usuario(), dto, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Todas las tiendas con su arbitrio calculado y lo guardado en el período.</summary>
    [HttpGet("calculo")]
    public async Task<ActionResult<ArbitrioCalculoDto>> Calculo(
        [FromQuery] int mes, [FromQuery] int anno, CancellationToken ct)
    {
        if (!TryGetContext(out _, out var empresaId, out var error)) return error;
        try
        {
            return Ok(await _service.ObtenerCalculoAsync(empresaId, mes, anno, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Guarda los arbitrios del período y reemplaza al guardado anterior, que queda en el historial.</summary>
    [HttpPost("generar")]
    public async Task<ActionResult<ArbitrioGeneracionDto>> Generar(
        [FromBody] GenerarArbitriosPeriodoDto dto, CancellationToken ct)
    {
        if (!TryGetContext(out _, out var empresaId, out var error)) return error;
        try
        {
            return Ok(await _service.GenerarAsync(empresaId, Usuario(), dto, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            // Sin factor, nada que guardar, nada cambió u otro guardado en curso: el pedido es
            // válido, pero el estado actual no lo permite.
            return Conflict(new { message = ex.Message });
        }
    }

    /// <summary>Guardados registrados, del más reciente al más antiguo.</summary>
    [HttpGet("generaciones")]
    public async Task<ActionResult<IReadOnlyList<ArbitrioGeneracionDto>>> Generaciones(
        [FromQuery] int? anno, CancellationToken ct)
    {
        if (!TryGetContext(out _, out var empresaId, out var error)) return error;
        return Ok(await _service.ListarGeneracionesAsync(empresaId, anno, ct));
    }

    /// <summary>Un guardado con la foto de cada tienda.</summary>
    [HttpGet("generaciones/{id:int}")]
    public async Task<ActionResult<ArbitrioGeneracionConDetalleDto>> Generacion(int id, CancellationToken ct)
    {
        if (!TryGetContext(out _, out var empresaId, out var error)) return error;
        var generacion = await _service.ObtenerGeneracionAsync(empresaId, id, ct);
        return generacion is null
            ? NotFound(new { message = "No existe ese guardado de arbitrios." })
            : Ok(generacion);
    }

    private string Usuario() =>
        User.FindFirst(ClaimTypes.Name)?.Value
        ?? User.FindFirst(ClaimTypes.Email)?.Value
        ?? "sistema";

    private bool TryGetContext(out int usuarioId, out int empresaId, out ActionResult error)
    {
        usuarioId = 0; empresaId = 0; error = Unauthorized();
        var uid = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var eid = User.FindFirst("empresa_id")?.Value;
        return int.TryParse(uid, out usuarioId) && int.TryParse(eid, out empresaId);
    }
}
