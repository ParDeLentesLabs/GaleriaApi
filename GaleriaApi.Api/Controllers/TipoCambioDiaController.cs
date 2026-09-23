using System.Security.Claims;
using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

/// <summary>
/// El tipo de cambio del día que escribe la oficina: lo lee cualquiera con sesión (Cobranza lo
/// necesita para los cobros en dólares) y solo lo escribe quien tiene Tipo de Cambio.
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
    [HttpPost]
    public async Task<ActionResult<TipoCambioDiaDto>> Guardar([FromBody] GuardarTipoCambioDiaDto dto, CancellationToken ct)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error)) return error;

        var usuario = User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst("username")?.Value ?? "";

        try
        {
            return Ok(await _service.GuardarAsync(usuarioId, empresaId, dto, usuario, ct));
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

        return int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out usuarioId)
            && int.TryParse(User.FindFirst("empresa_id")?.Value, out empresaId);
    }
}
