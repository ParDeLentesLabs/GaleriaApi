using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/conceptos-egreso")]
[Authorize(Policy = "AccessToken")]
// Conceptos de egreso: los usa Gastos, los define el plan de cuentas.
[LecturaLibre]
[Modulo(14)]
public sealed class ConceptoEgresoController : ControllerBase
{
    private readonly IConceptoEgresoService _service;
    public ConceptoEgresoController(IConceptoEgresoService service) => _service = service;

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ConceptoEgresoDto>>> Listar(CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        return Ok(await _service.ListarAsync(empresaId, ct));
    }

    [HttpPost]
    public async Task<ActionResult<ConceptoEgresoDto>> Crear([FromBody] SaveConceptoEgresoDto dto, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try
        {
            var result = await _service.CrearAsync(empresaId, dto, ct);
            return CreatedAtAction(nameof(Listar), new { }, result);
        }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ConceptoEgresoDto>> Actualizar(int id, [FromBody] SaveConceptoEgresoDto dto, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try
        {
            var result = await _service.ActualizarAsync(empresaId, id, dto, ct);
            if (result is null) return NotFound(new { message = "Concepto no encontrado." });
            return Ok(result);
        }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Eliminar(int id, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        var ok = await _service.EliminarAsync(empresaId, id, ct);
        return ok ? NoContent() : NotFound();
    }

    private bool TryGetEmpresaId(out int empresaId)
    {
        empresaId = 0;
        return int.TryParse(User.FindFirst("empresa_id")?.Value, out empresaId);
    }
}
