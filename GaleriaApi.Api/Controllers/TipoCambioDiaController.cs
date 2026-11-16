using System.Security.Claims;
using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

/// <summary>
/// El tipo de cambio del día que escribe la oficina: lo lee cualquiera con sesión (Cobranza lo
/// necesita para los cobros en dólares). Cargar el de hoy puede también quien cobra o registra
/// egresos; corregirlo, o cargar el de otro día, solo quien tiene Tipo de Cambio.
/// </summary>
[ApiController]
[Route("api/tipo-cambio-dia")]
[Authorize(Policy = "AccessToken")]
[LecturaLibre]
[Modulo(19)]
public sealed class TipoCambioDiaController : ControllerBase
{
    private readonly ITipoCambioDiaService _service;

    public TipoCambioDiaController(ITipoCambioDiaService service)
    {
        _service = service;
    }

    /// <summary>El vigente de la fecha (hoy si no se indica). 204 si ese día aún no se cargó.</summary>
    [HttpGet("vigente")]
    public async Task<ActionResult<TipoCambioDiaDto>> Vigente([FromQuery] DateTime? fecha, CancellationToken ct)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error)) return error;

        try
        {
            var dia = await _service.ObtenerVigenteAsync(usuarioId, empresaId, fecha, ct);
            return dia is null ? NoContent() : Ok(dia);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Histórico, con las correcciones de cada día.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<TipoCambioDiaDto>>> Listar(
        [FromQuery] DateTime? desde, [FromQuery] DateTime? hasta,
        [FromQuery] bool soloVigentes = false, [FromQuery] int take = 200,
        CancellationToken ct = default)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error)) return error;

        try
        {
            return Ok(await _service.ListarAsync(usuarioId, empresaId, desde, hasta, soloVigentes, take, ct));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Guarda el tipo de cambio del día (o lo corrige, dejando el anterior en el histórico).</summary>
    /// <remarks>
    /// Además de Tipo de Cambio (19), lo puede cargar quien cobra (30) o registra egresos (31): sin
    /// él no pueden trabajar en dólares, y darles el módulo 19 les dejaría tocar el de SUNAT. A ellos
    /// el servicio solo les deja cargar el de hoy, una vez.
    /// </remarks>
    [HttpPost]
    [Modulo(19, 30, 31)]
    public async Task<ActionResult<TipoCambioDiaDto>> Guardar([FromBody] GuardarTipoCambioDiaDto dto, CancellationToken ct)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error)) return error;

        var usuario = User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst("username")?.Value ?? "";
        var superAdmin = User.HasClaim("is_superadmin", "true") || User.IsInRole("SuperAdmin");
        var puedeCorregir = ReglasTipoCambioDia.PuedeCorregir(
            superAdmin, SeccionesInicio.Leer(User.FindFirst("modulos")?.Value));

        try
        {
            return Ok(await _service.GuardarAsync(usuarioId, empresaId, dto, usuario, puedeCorregir, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            // Ya estaba cargado y quien lo intenta no puede corregirlo.
            return Conflict(new { message = ex.Message });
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

        return int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out usuarioId)
            && int.TryParse(User.FindFirst("empresa_id")?.Value, out empresaId);
    }
}
