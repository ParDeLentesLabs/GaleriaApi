using System.Security.Claims;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/padron")]
[Authorize(Policy = "AccessToken")]
public sealed class PadronController : ControllerBase
{
    private readonly IPadronService _padronService;

    public PadronController(IPadronService padronService)
    {
        _padronService = padronService;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PadronDto>>> GetByEmpresa(CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var items = await _padronService.ListarPorEmpresaAsync(usuarioId, empresaId, cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost]
    public async Task<ActionResult> Create([FromBody] PadronSaveDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        if (dto is null || string.IsNullOrWhiteSpace(dto.Puesto) || string.IsNullOrWhiteSpace(dto.Nombre))
        {
            return BadRequest(new { message = "Puesto y nombre son obligatorios." });
        }

        try
        {
            var id = await _padronService.CrearAsync(usuarioId, empresaId, dto, cancellationToken);
            return Ok(new { id });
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

    [HttpPut("{padronId:int}")]
    public async Task<ActionResult> Update(int padronId, [FromBody] PadronSaveDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        if (dto is null || string.IsNullOrWhiteSpace(dto.Puesto) || string.IsNullOrWhiteSpace(dto.Nombre))
        {
            return BadRequest(new { message = "Puesto y nombre son obligatorios." });
        }

        try
        {
            var updated = await _padronService.ActualizarAsync(usuarioId, empresaId, padronId, dto, cancellationToken);
            if (!updated)
            {
                return NotFound(new { message = "Registro no encontrado." });
            }

            return Ok(new { success = true });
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

    [HttpDelete("{padronId:int}")]
    public async Task<ActionResult> Delete(int padronId, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var deleted = await _padronService.EliminarAsync(usuarioId, empresaId, padronId, cancellationToken);
            if (!deleted)
            {
                return NotFound(new { message = "Registro no encontrado." });
            }

            return Ok(new { success = true });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost("{padronId:int}/renovar")]
    public async Task<ActionResult> Renovar(int padronId, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var newId = await _padronService.RenovarAsync(usuarioId, empresaId, padronId, cancellationToken);
            if (!newId.HasValue)
            {
                return NotFound(new { message = "Registro no encontrado." });
            }

            return Ok(new { id = newId.Value });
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
            return false;
        }

        return true;
    }
}
