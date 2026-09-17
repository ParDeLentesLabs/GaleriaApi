using System.Security.Claims;
using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/descuentos")]
[Authorize(Policy = "AccessToken")]
// Descuentos por inicio de contrato a mitad de mes. Aplicar rebaja la cuota de mantenimiento
// que se cobra; no hay alta ni edición manual de la tabla, que dejaría descuentos registrados
// sin efecto en la deuda.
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

    [HttpGet("calcular")]
    public async Task<ActionResult> Calcular([FromQuery] int mes, [FromQuery] int anno, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        if (mes < 1 || mes > 12) return BadRequest(new { message = "Mes debe estar entre 1 y 12." });
        if (anno < 2000 || anno > 2100) return BadRequest(new { message = "Año inválido." });
        var filas = await _service.CalcularAsync(empresaId, mes, anno, ct);
        return Ok(filas);
    }

    [HttpPost("aplicar")]
    public async Task<ActionResult> Aplicar([FromBody] AplicarDescuentosDto dto, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        if (dto is null || dto.Filas.Count == 0)
            return BadRequest(new { message = "Seleccione al menos un contrato." });
        try
        {
            var aplicados = await _service.AplicarAsync(empresaId, dto, Usuario(), ct);
            var total = aplicados.Sum(a => a.Descuento);
            return Ok(new
            {
                aplicados,
                total,
                message = $"Se aplicaron {aplicados.Count} descuento(s) por S/ {total:N2}.",
            });
        }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
    }

    [HttpPost("{id:int}/quitar")]
    public async Task<ActionResult> Quitar(int id, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try
        {
            var quitado = await _service.QuitarAsync(empresaId, id, Usuario(), ct);
            if (quitado is null)
                return NotFound(new { message = "No existe ese descuento." });
            return Ok(new
            {
                quitado,
                message = $"Se quitó el descuento de la tienda {quitado.Tienda}: S/ {quitado.Restituido:N2} vuelven a su deuda de mantenimiento.",
            });
        }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
    }

    private string Usuario() =>
        User.FindFirst(ClaimTypes.Name)?.Value
        ?? User.FindFirst(ClaimTypes.Email)?.Value
        ?? "sistema";

    private bool TryGetEmpresaId(out int empresaId)
    {
        empresaId = 0;
        return int.TryParse(User.FindFirst("empresa_id")?.Value, out empresaId);
    }
}
