using GaleriaApi.Api.Authorization;
using System.Security.Claims;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/constantes")]
[Authorize(Policy = "AccessToken")]
// Constantes del sistema (tarifas, factores, topes): configuración que solo ve y cambia el SuperAdmin. Ninguna otra pantalla las
// lee, y una constante puede guardar un dato que no conviene mostrar a cualquier sesión (F-05).
[Modulo(16)]
public sealed class ConstantesController : ControllerBase
{
    private readonly IConstanteService _service;
    public ConstantesController(IConstanteService service) => _service = service;

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ConstanteDto>>> Listar(CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        return Ok(await _service.ListarAsync(empresaId, ct));
    }

    [HttpPut("{clave}")]
    public async Task<ActionResult<ConstanteDto>> Actualizar(string clave, [FromBody] ActualizarConstanteDto dto, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try
        {
            var result = await _service.ActualizarAsync(empresaId, clave, dto.Valor, ct);
            return Ok(result);
        }
        catch (InvalidOperationException ex) { return NotFound(new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost]
    public async Task<ActionResult<ConstanteDto>> Crear([FromBody] CrearConstanteDto dto, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        if (string.IsNullOrWhiteSpace(dto.Clave))
            return BadRequest(new { message = "La clave es obligatoria." });
        try
        {
            var result = await _service.CrearAsync(empresaId, dto, ct);
            return CreatedAtAction(nameof(Listar), new { }, result);
        }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Eliminar(int id, CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try
        {
            var ok = await _service.EliminarAsync(id, empresaId, ct);
            return ok ? NoContent() : NotFound();
        }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
    }

    private bool TryGetEmpresaId(out int empresaId)
    {
        empresaId = 0;
        return int.TryParse(User.FindFirst("empresa_id")?.Value, out empresaId);
    }
}
