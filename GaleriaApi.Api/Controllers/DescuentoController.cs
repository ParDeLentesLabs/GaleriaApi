using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/descuentos")]
[Authorize(Policy = "AccessToken")]
// Descuentos.
[Modulo(37)]
public sealed class DescuentoController : ControllerBase
{
    private readonly IDescuentoService _service;
    public DescuentoController(IDescuentoService service) => _service = service;

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<DescuentoDto>>> GetAll(CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        return Ok(await _service.ListarAsync(empresaId, ct));
    }

    [HttpPost]
    public async Task<ActionResult> Create([FromBody] SaveDescuentoDto dto, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try
        {
            var id = await _service.CrearAsync(empresaId, dto, ct);
            return Ok(new { id, message = "Descuento creado correctamente." });
        }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult> Update(int id, [FromBody] SaveDescuentoDto dto, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try
        {
            await _service.ActualizarAsync(id, empresaId, dto, ct);
            return Ok(new { message = "Descuento actualizado correctamente." });
        }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpDelete("{id:int}")]
    public async Task<ActionResult> Delete(int id, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        await _service.EliminarAsync(id, empresaId, ct);
        return Ok(new { message = "Descuento eliminado correctamente." });
    }

    [HttpGet("calcular")]
    public async Task<ActionResult> Calcular([FromQuery] int mes, [FromQuery] int anno, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        if (mes < 1 || mes > 12) return BadRequest(new { message = "Mes debe estar entre 1 y 12." });
        if (anno < 2000 || anno > 2100) return BadRequest(new { message = "Año inválido." });
        var filas = await _service.CalcularAsync(empresaId, mes, anno, ct);
        return Ok(filas);
    }

    [HttpPost("grabar")]
    public async Task<ActionResult> Grabar([FromBody] GrabarDescuentosDto dto, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        if (dto is null || dto.Filas.Count == 0)
            return BadRequest(new { message = "No hay filas para grabar." });
        try
        {
            var afectados = await _service.GrabarAsync(empresaId, dto, ct);
            return Ok(new { afectados, message = $"Se grabaron {afectados} descuento(s) correctamente." });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    private bool TryGetEmpresaId(out int empresaId)
    {
        empresaId = 0;
        return int.TryParse(User.FindFirst("empresa_id")?.Value, out empresaId);
    }
}
