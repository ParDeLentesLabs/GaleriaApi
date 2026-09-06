using GaleriaApi.Api.Authorization;
using System.Security.Claims;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/situacion-actual")]
[Authorize(Policy = "AccessToken")]
// Saldos de la tienda, base de la pantalla de cobranza.
[LecturaLibre]
[Modulo(13)]
public sealed class SituacionActualController : ControllerBase
{
    private readonly ISituacionActualService _situacionService;

    public SituacionActualController(ISituacionActualService situacionService)
    {
        _situacionService = situacionService;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<SituacionActualDto>>> GetByEmpresa(CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var items = await _situacionService.ListarPorEmpresaAsync(usuarioId, empresaId, cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpGet("tienda/{tienda}")]
    public async Task<ActionResult<IReadOnlyList<SituacionActualDto>>> GetByTienda(string tienda, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        if (string.IsNullOrWhiteSpace(tienda))
        {
            return BadRequest(new { message = "La tienda es obligatoria." });
        }

        try
        {
            var items = await _situacionService.ListarPorTiendaAsync(usuarioId, empresaId, tienda.Trim(), cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpGet("padron")]
    public async Task<ActionResult<IReadOnlyList<SituacionActualDto>>> GetByPadron(CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var items = await _situacionService.ListarRelacionPadronAsync(usuarioId, empresaId, cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpGet("reg/{reg:int}")]
    public async Task<ActionResult<IReadOnlyList<SituacionActualDto>>> GetByReg(int reg, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        if (reg <= 0)
        {
            return BadRequest(new { message = "El reg debe ser un número mayor a 0." });
        }

        try
        {
            var items = await _situacionService.ListarPorRegAsync(usuarioId, empresaId, reg, cancellationToken);
            return Ok(items);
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
