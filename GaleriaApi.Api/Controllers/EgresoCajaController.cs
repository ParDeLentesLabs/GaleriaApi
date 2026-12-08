using GaleriaApi.Api.Authorization;
using System.Security.Claims;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/egreso-caja")]
[Authorize(Policy = "AccessToken")]
// Egresos de caja.
[Modulo(31)]
public sealed class EgresoCajaController : ControllerBase
{
    private readonly IEgresoCajaService _service;

    public EgresoCajaController(IEgresoCajaService service)
    {
        _service = service;
    }

    [HttpGet("recibo/{recibo}")]
    public async Task<ActionResult<EgresoCajaDto>> ObtenerPorRecibo(string recibo, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error)) return error;
        try
        {
            var item = await _service.ObtenerPorReciboAsync(usuarioId, empresaId, recibo, cancellationToken);
            return item is null ? NotFound(new { message = $"No se encontró el recibo '{recibo}'." }) : Ok(item);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost]
    public async Task<ActionResult<EgresoCajaDto>> Grabar([FromBody] GrabarEgresoCajaDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error)) return error;
        var usuario = User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst("username")?.Value ?? "sistema";

        try
        {
            var saved = await _service.GrabarAsync(usuarioId, empresaId, dto, usuario, cancellationToken, Administracion.EsAdministrador(User));
            return Ok(saved);
        }
        catch (CajaCerradaException ex)
        {
            return Conflict(new { message = ex.Message, codigo = ex.Codigo });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            // Número tomado por otro cajero o egreso anulado.
            return Conflict(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpDelete("recibo/{recibo}")]
    [SoloAdministracion("Anular un egreso lo hace la administración: el administrador de la galería o el SuperAdmin.")]
    public async Task<IActionResult> Anular(string recibo, [FromQuery] string? motivo, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error)) return error;
        var usuario = User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst("username")?.Value ?? "sistema";

        try
        {
            var anulado = await _service.AnularAsync(usuarioId, empresaId, recibo, usuario, motivo, cancellationToken);
            if (!anulado)
            {
                var existente = await _service.ObtenerPorReciboAsync(usuarioId, empresaId, recibo, cancellationToken);
                return existente is { Estado: false }
                    ? Conflict(new { message = $"El egreso {recibo} ya estaba anulado." })
                    : NotFound(new { message = $"No se encontro el egreso con recibo '{recibo}'." });
            }

            return NoContent();
        }
        catch (CajaCerradaException ex)
        {
            return Conflict(new { message = ex.Message, codigo = ex.Codigo });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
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

        var uid = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var eid = User.FindFirst("empresa_id")?.Value;

        if (!int.TryParse(uid, out usuarioId) || !int.TryParse(eid, out empresaId))
            return false;

        return true;
    }
}