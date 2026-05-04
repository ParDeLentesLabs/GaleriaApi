using System.Security.Claims;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/locales-comerciales")]
[Authorize(Policy = "AccessToken")]
public sealed class LocalesComercialesController : ControllerBase
{
    private readonly ILocalComercialService _service;

    public LocalesComercialesController(ILocalComercialService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<LocalComercialDto>>> GetAll(CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var items = await _service.ListarPorEmpresaAsync(usuarioId, empresaId, cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpGet("piso/{pisoId:int}")]
    public async Task<ActionResult<IReadOnlyList<LocalComercialDto>>> GetByPiso(int pisoId, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var items = await _service.ListarPorPisoAsync(usuarioId, empresaId, pisoId, cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<LocalComercialDto>> GetById(int id, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var item = await _service.ObtenerPorIdAsync(usuarioId, empresaId, id, cancellationToken);
            return item is null ? NotFound() : Ok(item);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost]
    public async Task<ActionResult<LocalComercialDto>> Create([FromBody] LocalComercialSaveDto dto, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var created = await _service.CrearAsync(usuarioId, empresaId, dto, cancellationToken);
            return CreatedAtAction(nameof(GetById), new { id = created.TiendaId }, created);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<LocalComercialDto>> Update(int id, [FromBody] LocalComercialSaveDto dto, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var updated = await _service.ActualizarAsync(usuarioId, empresaId, id, dto, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var deleted = await _service.EliminarAsync(usuarioId, empresaId, id, cancellationToken);
            return deleted ? NoContent() : NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    private bool TryGetContext(out int usuarioId, out int empresaId, out ActionResult error)
    {
        usuarioId = 0;
        empresaId = 0;
        error = Unauthorized();

        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var empresaIdClaim = User.FindFirst("empresa_id")?.Value;

        if (!int.TryParse(userIdClaim, out usuarioId) || !int.TryParse(empresaIdClaim, out empresaId))
        {
            error = Unauthorized(new { message = "Token invalido o sin empresa seleccionada." });
            return false;
        }

        return true;
    }
}
