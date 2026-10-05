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
// Saldos de cada contrato, calculados al consultarlos: base de la Situación Actual (13), de Cobranzas (30), de la Anulación de
// Recibos (34) y del historial de Contratos (5014). Llevan nombres y deuda de inquilinos: ningún otro rol los lee (F-05).
[Modulo(13, 30, 34, 5014)]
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

    /// <summary>
    /// Historial del cliente: todos sus contratos (por DNI, RUC o ficha de inquilino) y los de su
    /// tienda, cada uno con su situación, de qué contrato viene y en cuál se renovó, más los
    /// memorándums que se le enviaron.
    /// </summary>
    [HttpGet("historial/{padronId:int}")]
    public async Task<ActionResult<HistorialContratosDto>> GetHistorial(int padronId, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var historial = await _situacionService.ObtenerHistorialAsync(usuarioId, empresaId, padronId, cancellationToken);
            return historial is null
                ? NotFound(new { message = "No se encontró el contrato." })
                : Ok(historial);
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
