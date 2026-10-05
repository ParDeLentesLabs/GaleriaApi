using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/series")]
[Authorize(Policy = "AccessToken")]
// Las series numeran los recibos que emite cualquier cobro, pero la lista y su mantenimiento son configuración del SuperAdmin:
// el servidor toma la serie al emitir el recibo, ninguna pantalla de cobro la lee (F-05).
[Modulo(21)]
public sealed class SeriesController : ControllerBase
{
    private readonly ISerieReciboService _service;
    public SeriesController(ISerieReciboService service) => _service = service;

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<SerieReciboDto>>> Listar(CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        return Ok(await _service.ListarAsync(empresaId, ct));
    }

    [HttpPost]
    public async Task<ActionResult<SerieReciboDto>> Crear([FromBody] CrearSerieReciboDto dto, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        if (string.IsNullOrWhiteSpace(dto.Codigo))
            return BadRequest(new { message = "El código es obligatorio." });
        try
        {
            var result = await _service.CrearAsync(empresaId, dto, ct);
            return CreatedAtAction(nameof(Listar), new { }, result);
        }
        // Solo los motivos de validación vuelven tal cual; un código repetido o un texto largo los responde el manejador
        // de errores (409 / 400) sin nombrar la base ni la tabla, como hacía este catch (F-06 del CODIGO 123).
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPut("{serieId:int}")]
    public async Task<ActionResult<SerieReciboDto>> Actualizar(int serieId, [FromBody] ActualizarSerieReciboDto dto, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        var result = await _service.ActualizarAsync(empresaId, serieId, dto, ct);
        if (result is null) return NotFound(new { message = "Serie no encontrada." });
        return Ok(result);
    }

    [HttpDelete("{serieId:int}")]
    public async Task<IActionResult> Eliminar(int serieId, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        var ok = await _service.EliminarAsync(serieId, empresaId, ct);
        return ok ? NoContent() : NotFound();
    }

    private bool TryGetEmpresaId(out int empresaId)
    {
        empresaId = 0;
        return int.TryParse(User.FindFirst("empresa_id")?.Value, out empresaId);
    }
}
