using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/tipo-cambio")]
[Authorize(Policy = "AccessToken")]
// El tipo de cambio se muestra en la cabecera de todas las pantallas.
[LecturaLibre]
[Modulo(19)]
public sealed class TipoCambioController : ControllerBase
{
    private readonly ITipoCambioService _service;

    public TipoCambioController(ITipoCambioService service)
    {
        _service = service;
    }

    /// <summary>
    /// Devuelve el TC de hoy (desde BD o consultando peruapi.com si no existe).
    /// </summary>
    [HttpGet("hoy")]
    public async Task<ActionResult<ApiResponse<TipoCambioDto>>> ObtenerHoy(CancellationToken ct)
    {
        var result = await _service.ObtenerHoyAsync(ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    /// <summary>
    /// Sincroniza (o recupera) el TC para una fecha específica.
    /// </summary>
    [HttpPost("sincronizar")]
    public async Task<ActionResult<ApiResponse<TipoCambioDto>>> SincronizarFecha(
        [FromQuery] string fecha, CancellationToken ct)
    {
        if (!DateOnly.TryParse(fecha, out var fechaParsed))
            return BadRequest(ApiResponse<TipoCambioDto>.ErrorResponse("Formato de fecha inválido. Use yyyy-MM-dd"));

        var result = await _service.SincronizarFechaAsync(fechaParsed, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    /// <summary>
    /// Graba o corrige a mano el tipo de cambio de una fecha (SUNAT no publica feriados y a
    /// veces hay que arreglar un valor cargado mal), como el «Tipo de Cambio» de FoxPro.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<ApiResponse<TipoCambioDto>>> GuardarManual(
        [FromBody] TipoCambioManualDto dto, CancellationToken ct)
    {
        var usuario = User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst("username")?.Value ?? "";
        var result = await _service.GuardarManualAsync(dto, usuario, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    /// <summary>Borra el tipo de cambio de una fecha.</summary>
    [HttpDelete("{fecha}")]
    public async Task<ActionResult<ApiResponse<bool>>> Eliminar(string fecha, CancellationToken ct)
    {
        if (!DateOnly.TryParse(fecha, out var fechaParsed))
            return BadRequest(ApiResponse<bool>.ErrorResponse("Formato de fecha inválido. Use yyyy-MM-dd"));

        var result = await _service.EliminarAsync(fechaParsed, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    /// <summary>
    /// Lista paginada con filtros opcionales: anio, mes, fechaDesde, fechaHasta.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<ApiResponse<TipoCambioPagedDto>>> Listar(
        [FromQuery] int pagina = 1,
        [FromQuery] int porPagina = 20,
        [FromQuery] int? anio = null,
        [FromQuery] int? mes = null,
        [FromQuery] string? fechaDesde = null,
        [FromQuery] string? fechaHasta = null,
        CancellationToken ct = default)
    {
        var result = await _service.ListarAsync(pagina, porPagina, anio, mes, fechaDesde, fechaHasta, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }
}
