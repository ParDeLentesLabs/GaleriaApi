using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/impuestos")]
[Authorize(Policy = "AccessToken")]
// Impuestos.
[Modulo(42)]
public sealed class ImpuestosController : ControllerBase
{
    private readonly IImpuestosService _service;
    public ImpuestosController(IImpuestosService service) => _service = service;

    // ── Constantes ────────────────────────────────────────────────────────
    // Las constantes son configuración del sistema (Impuestos → Constantes, 4018); Datos SUNAT (4021) las lee. Antes bastaba el 42 y un
    // administrador o un contador podían cambiarlas (A5 del CODIGO 123).
    [Modulo(4018, 4021)]
    [HttpGet("constantes")]
    public async Task<ActionResult<ConstanteImpuestoDto>> ObtenerConstantes(CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        return Ok(await _service.ObtenerConstantesAsync(empresaId, ct));
    }

    [Modulo(4018)]
    [HttpPut("constantes")]
    public async Task<ActionResult<ConstanteImpuestoDto>> GuardarConstantes(
        [FromBody] ActualizarConstanteImpuestoDto dto, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        return Ok(await _service.GuardarConstantesAsync(empresaId, dto, ct));
    }

    // ── Periodos ──────────────────────────────────────────────────────────
    [HttpGet("periodos")]
    public async Task<ActionResult<IReadOnlyList<PeriodoImpuestoDto>>> ListarPeriodos(CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        return Ok(await _service.ListarPeriodosAsync(empresaId, ct));
    }

    [HttpPost("periodos")]
    public Task<ActionResult> CrearPeriodo([FromBody] CrearPeriodoDto dto, CancellationToken ct) =>
        Ejecutar(async empresaId =>
        {
            var result = await _service.CrearPeriodoAsync(empresaId, dto, ct);
            return CreatedAtAction(nameof(ListarPeriodos), new { }, result);
        });

    /// <summary>Vencimiento y tipo de cambio del período.</summary>
    [HttpPut("periodos/{periodoId:int}")]
    public Task<ActionResult> ActualizarPeriodo(int periodoId, [FromBody] ActualizarPeriodoDto dto, CancellationToken ct) =>
        Ejecutar(async empresaId => Ok(await _service.ActualizarPeriodoAsync(periodoId, empresaId, dto, ct)));

    /// <summary>Borra un período creado por error (solo si no tiene filas).</summary>
    [HttpDelete("periodos/{periodoId:int}")]
    public Task<ActionResult> EliminarPeriodo(int periodoId, CancellationToken ct) =>
        Ejecutar(async empresaId =>
        {
            await _service.EliminarPeriodoAsync(periodoId, empresaId, ct);
            return NoContent();
        });

    [HttpPost("periodos/{periodoId:int}/cerrar")]
    public Task<ActionResult> CerrarPeriodo(int periodoId, CancellationToken ct) =>
        Ejecutar(async empresaId => Ok(await _service.CerrarPeriodoAsync(periodoId, empresaId, ct)));

    [HttpPost("periodos/{periodoId:int}/reabrir")]
    public Task<ActionResult> ReabrirPeriodo(int periodoId, CancellationToken ct) =>
        Ejecutar(async empresaId => Ok(await _service.ReabrirPeriodoAsync(periodoId, empresaId, ct)));

    // ── Generar impuesto (arren.scx) ──────────────────────────────────────
    /// <summary>Contratos vigentes con el impuesto calculado con el TC indicado (sin grabar).</summary>
    [HttpGet("periodos/{periodoId:int}/propuesta")]
    public Task<ActionResult> Propuesta(int periodoId, [FromQuery] decimal? tipoCambio, CancellationToken ct) =>
        Ejecutar(async empresaId => Ok(await _service.ObtenerPropuestaAsync(periodoId, empresaId, tipoCambio, ct)));

    /// <summary>Graba los contratos marcados como la declaración del período.</summary>
    [HttpPost("periodos/{periodoId:int}/grabar")]
    public Task<ActionResult> Grabar(int periodoId, [FromBody] GrabarImpuestoDto dto, CancellationToken ct) =>
        Ejecutar(async empresaId => Ok(await _service.GrabarAsync(periodoId, empresaId, dto, ct)));

    [HttpGet("periodos/{periodoId:int}/resumen")]
    public Task<ActionResult> ObtenerResumen(int periodoId, CancellationToken ct) =>
        Ejecutar(async empresaId => Ok(await _service.ObtenerResumenPeriodoAsync(periodoId, empresaId, ct)));

    // ── Datos de SUNAT (cuadro2.scx) ──────────────────────────────────────
    [HttpPut("periodos/{periodoId:int}/sunat")]
    public Task<ActionResult> GuardarSunat(int periodoId, [FromBody] GuardarSunatDto dto, CancellationToken ct) =>
        Ejecutar(async empresaId => Ok(await _service.GuardarSunatAsync(periodoId, empresaId, dto, ct)));

    [HttpDelete("periodos/{periodoId:int}/filas/{arrendamientoId:int}")]
    public Task<ActionResult> EliminarFila(int periodoId, int arrendamientoId, CancellationToken ct) =>
        Ejecutar(async empresaId => Ok(await _service.EliminarFilaAsync(periodoId, arrendamientoId, empresaId, ct)));

    // ── Reporte anual (rimpuesto.FRX) ─────────────────────────────────────
    [HttpGet("reporte-anual")]
    public Task<ActionResult> ReporteAnual([FromQuery] int anio, CancellationToken ct) =>
        Ejecutar(async empresaId => Ok(await _service.ReporteAnualAsync(empresaId, anio, ct)));

    private async Task<ActionResult> Ejecutar(Func<int, Task<ActionResult>> accion)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try
        {
            return await accion(empresaId);
        }
        catch (ArgumentException ex)          { return BadRequest(new { message = ex.Message }); }
        catch (KeyNotFoundException ex)       { return NotFound(new { message = ex.Message }); }
        catch (InvalidOperationException ex)  { return Conflict(new { message = ex.Message }); }
    }

    private bool TryGetEmpresaId(out int empresaId)
    {
        empresaId = 0;
        return int.TryParse(User.FindFirst("empresa_id")?.Value, out empresaId);
    }
}
