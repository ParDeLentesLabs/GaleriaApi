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
    [HttpGet("constantes")]
    public async Task<ActionResult<ConstanteImpuestoDto>> ObtenerConstantes(CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        return Ok(await _service.ObtenerConstantesAsync(empresaId, ct));
    }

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
    public async Task<ActionResult<PeriodoImpuestoDto>> CrearPeriodo(
        [FromBody] CrearPeriodoDto dto, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try
        {
            var result = await _service.CrearPeriodoAsync(empresaId, dto, ct);
            return CreatedAtAction(nameof(ListarPeriodos), new { }, result);
        }
        catch (ArgumentException ex)    { return BadRequest(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
    }

    [HttpPost("periodos/{periodoId:int}/cerrar")]
    public async Task<ActionResult<PeriodoImpuestoDto>> CerrarPeriodo(int periodoId, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try
        {
            return Ok(await _service.CerrarPeriodoAsync(periodoId, empresaId, ct));
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("periodos/{periodoId:int}/reabrir")]
    public async Task<ActionResult<PeriodoImpuestoDto>> ReabrirPeriodo(int periodoId, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try
        {
            return Ok(await _service.ReabrirPeriodoAsync(periodoId, empresaId, ct));
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("periodos/cargar-historicos")]
    public async Task<ActionResult<CargarHistoricosResultadoDto>> CargarHistoricos(CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        var result = await _service.CargarHistoricosAsync(empresaId, ct);
        return Ok(result);
    }

    // ── Arrendamiento ─────────────────────────────────────────────────────
    [HttpPost("periodos/{periodoId:int}/generar")]
    public async Task<ActionResult<ResumenImpuestoPeriodoDto>> GenerarArrendamiento(int periodoId, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try
        {
            return Ok(await _service.GenerarArrendamientoAsync(periodoId, empresaId, ct));
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("periodos/{periodoId:int}/resumen")]
    public async Task<ActionResult<ResumenImpuestoPeriodoDto>> ObtenerResumen(int periodoId, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try
        {
            return Ok(await _service.ObtenerResumenPeriodoAsync(periodoId, empresaId, ct));
        }
        catch (InvalidOperationException ex) { return NotFound(new { message = ex.Message }); }
    }

    private bool TryGetEmpresaId(out int empresaId)
    {
        empresaId = 0;
        return int.TryParse(User.FindFirst("empresa_id")?.Value, out empresaId);
    }
}
