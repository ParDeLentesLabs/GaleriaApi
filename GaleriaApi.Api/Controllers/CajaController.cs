using System.Globalization;
using System.Security.Claims;
using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

/// <summary>
/// Cierre de caja por día (revisión funcional del 07/12/2026): lo ve quien entra a Reportes (Movimiento de Caja) y lo
/// cierra la administración. Si nadie lo cierra, se cierra solo a las 00:00 de Lima (CierreCajaHostedService).
/// </summary>
[ApiController]
[Route("api/caja")]
[Authorize(Policy = "AccessToken")]
[Modulo(38)]
public sealed class CajaController : ControllerBase
{
    private readonly ICajaCierreService _service;

    public CajaController(ICajaCierreService service) => _service = service;

    /// <summary>La caja de hoy y los cierres del rango (por omisión, los últimos 30 días), con las reaperturas.</summary>
    [HttpGet("cierres")]
    public async Task<ActionResult<CajaCierresDto>> Listar([FromQuery] string? desde, [FromQuery] string? hasta, CancellationToken ct)
    {
        if (!TryGetContext(out _, out var empresaId, out var error)) return error;
        try
        {
            return Ok(await _service.ListarAsync(empresaId, Fecha(desde, "desde"), Fecha(hasta, "hasta"), ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Cierra la caja de hoy. Después, cobrar o anular en el día pide administración y motivo.</summary>
    [HttpPost("cierres/hoy")]
    [SoloAdministracion("Cerrar la caja lo hace la administración: el administrador de la galería o el SuperAdmin.")]
    public async Task<ActionResult<CajaDiaDto>> CerrarHoy(CancellationToken ct)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error)) return error;
        var usuario = User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst("username")?.Value ?? "sistema";
        return Ok(await _service.CerrarHoyAsync(empresaId, usuarioId, usuario, ct));
    }

    private static DateTime? Fecha(string? texto, string nombre)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        if (DateTime.TryParseExact(texto.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
            && f.Year is >= 2000 and <= 2100)
            return f;
        throw new ArgumentException($"La fecha «{nombre}» no es válida (use AAAA-MM-DD).");
    }

    private bool TryGetContext(out int usuarioId, out int empresaId, out ActionResult error)
    {
        usuarioId = 0;
        empresaId = 0;
        error = Unauthorized();
        var uid = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var eid = User.FindFirst("empresa_id")?.Value;
        return int.TryParse(uid, out usuarioId) && int.TryParse(eid, out empresaId);
    }
}
