using GaleriaApi.Api.Authorization;
using System.Security.Claims;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/gastos-mantenimiento")]
[Authorize(Policy = "AccessToken")]
// Generacion de gastos de mantenimiento.
[Modulo(29)]
public sealed class GastosMantenimientoController : ControllerBase
{
    private readonly IGastoMantenimientoService _service;

    public GastosMantenimientoController(IGastoMantenimientoService service)
    {
        _service = service;
    }

    /// <summary>
    /// Padrón activo (activo≠N, situacion=ACTUAL) para la empresa del JWT. Con mes, anno y
    /// cconcepto cada fila trae además el estado del cargo de ese período.
    /// </summary>
    [HttpGet("padron")]
    public async Task<ActionResult<IReadOnlyList<GastoMantenimientoItemDto>>> GetPadron(
        CancellationToken ct,
        [FromQuery] int? mes = null,
        [FromQuery] int? anno = null,
        [FromQuery] string? cconcepto = null)
    {
        if (!TryGetContext(out var _, out var empresaId, out var error)) return error;
        var items = await _service.ObtenerPadronAsync(empresaId, mes, anno, cconcepto, ct);
        return Ok(items);
    }

    /// <summary>Conceptos de mantenimiento distintos registrados en CtaCte.</summary>
    [HttpGet("conceptos")]
    public async Task<ActionResult<IReadOnlyList<ConceptoMantenimientoDto>>> GetConceptos(CancellationToken ct)
    {
        if (!TryGetContext(out var _, out var empresaId, out var error)) return error;
        var items = await _service.ObtenerConceptosAsync(empresaId, ct);
        return Ok(items);
    }

    /// <summary>Próximo número de recibo disponible (MAX + 1) en CtaCte.</summary>
    [HttpGet("proximo-recibo")]
    public async Task<ActionResult<int>> GetProximoRecibo(CancellationToken ct)
    {
        if (!TryGetContext(out var _, out var empresaId, out var error)) return error;
        var numero = await _service.ObtenerProximoReciboAsync(empresaId, ct);
        return Ok(new { numero });
    }

    /// <summary>Montos del mes anterior por puesto para el concepto dado.</summary>
    [HttpGet("mes-anterior")]
    public async Task<ActionResult<Dictionary<string, decimal>>> GetMesAnterior(
        [FromQuery] int mes, [FromQuery] int anno, [FromQuery] string cconcepto, CancellationToken ct)
    {
        if (!TryGetContext(out var _, out var empresaId, out var error)) return error;
        if (string.IsNullOrWhiteSpace(cconcepto))
            return BadRequest(new { message = "El parámetro cconcepto es requerido." });

        var dict = await _service.ObtenerMontosMesAnteriorAsync(empresaId, mes, anno, cconcepto, ct);
        return Ok(dict);
    }

    /// <summary>Genera registros en CtaCte para los puestos marcados.</summary>
    [Modulo(29, 5015)]
    [HttpPost("generar")]
    public async Task<ActionResult> Generar([FromBody] GenerarGastoMantenimientoDto dto, CancellationToken ct)
    {
        if (!TryGetContext(out var _, out var empresaId, out var error)) return error;

        try
        {
            var resultado = await _service.GenerarDeudaAsync(empresaId, dto, ct);
            return Ok(resultado);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            // Otra generación del mismo concepto y mes en curso.
            return Conflict(new { message = ex.Message });
        }
    }

    /// <summary>Padrón activo con lecturas de energía eléctrica.</summary>
    // Las lecturas de luz y de agua, y su factor, son de Deuda de Agua (5015): Gastos de Mantenimiento (29) no las toca (B-12).
    [Modulo(5015)]
    [HttpGet("padron-luz")]
    public async Task<ActionResult<IReadOnlyList<PadronLuzItemDto>>> GetPadronLuz(CancellationToken ct)
    {
        if (!TryGetContext(out var _, out var empresaId, out var error)) return error;
        var items = await _service.ObtenerPadronConLecturasAsync(empresaId, ct);
        return Ok(items);
    }

    /// <summary>Actualiza lecturas actuales en dbo.Padron (recalcula Consumo y Luz).</summary>
    [Modulo(5015)]
    [HttpPut("lecturas")]
    public async Task<ActionResult> ActualizarLecturas([FromBody] ActualizarLecturasDto dto, CancellationToken ct)
    {
        if (!TryGetContext(out var _, out var empresaId, out var error)) return error;
        if (dto.Lineas.Count == 0) return BadRequest(new { message = "No hay lecturas para guardar." });
        try
        {
            // Antes se respondia "guardadas correctamente" aunque no se hubiera tocado
            // ninguna tienda: con un puesto mal escrito el usuario se iba tranquilo y la
            // lectura no estaba en ningun lado.
            var guardadas = await _service.ActualizarLecturasAsync(empresaId, dto, ct);
            if (guardadas == 0)
                return NotFound(new { message = "Ninguna de las tiendas indicadas existe en el padron: no se guardo ninguna lectura." });

            return Ok(new { guardadas, message = $"{guardadas} lectura(s) guardadas correctamente." });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Padrón activo con lecturas de agua.</summary>
    [Modulo(5015)]
    [HttpGet("padron-agua")]
    public async Task<ActionResult<IReadOnlyList<PadronAguaItemDto>>> GetPadronAgua(CancellationToken ct)
    {
        if (!TryGetContext(out var _, out var empresaId, out var error)) return error;
        var items = await _service.ObtenerPadronConLecturasAguaAsync(empresaId, ct);
        return Ok(items);
    }

    /// <summary>
    /// Factor del agua (S/ por m³) con el que abre la pantalla —el último guardado— y sus últimos cambios. Sin
    /// histórico todavía, se deduce de las lecturas guardadas (importe ÷ consumo).
    /// </summary>
    [Modulo(5015)]
    [HttpGet("factor-agua")]
    public async Task<ActionResult<FactorAguaDto>> GetFactorAgua(CancellationToken ct)
    {
        if (!TryGetContext(out var _, out var empresaId, out var error)) return error;
        return Ok(await _service.ObtenerFactorAguaAsync(empresaId, ct));
    }

    /// <summary>
    /// Actualiza lecturas de agua en dbo.Padron (recalcula ConsumoAgua y Agua). Si el factor cambió, queda en el
    /// histórico con quien guardó.
    /// </summary>
    [Modulo(5015)]
    [HttpPut("lecturas-agua")]
    public async Task<ActionResult> ActualizarLecturasAgua([FromBody] ActualizarLecturasDto dto, CancellationToken ct)
    {
        if (!TryGetContext(out var _, out var empresaId, out var error)) return error;
        if (dto.Lineas.Count == 0) return BadRequest(new { message = "No hay lecturas para guardar." });
        try
        {
            var usuario = User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst("username")?.Value ?? "";
            var guardadas = await _service.ActualizarLecturasAguaAsync(empresaId, dto, usuario, ct);
            if (guardadas == 0)
                return NotFound(new { message = "Ninguna de las tiendas indicadas existe en el padron: no se guardo ninguna lectura." });

            return Ok(new { guardadas, message = $"{guardadas} lectura(s) de agua guardadas correctamente." });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    private bool TryGetContext(out int usuarioId, out int empresaId, out ActionResult error)
    {
        usuarioId = 0; empresaId = 0; error = Unauthorized();
        var uid = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var eid = User.FindFirst("empresa_id")?.Value;
        if (!int.TryParse(uid, out usuarioId) || !int.TryParse(eid, out empresaId)) return false;
        return true;
    }
}
