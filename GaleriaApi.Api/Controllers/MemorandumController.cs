using GaleriaApi.Api.Authorization;
using System.Security.Claims;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/memorandum")]
[Authorize(Policy = "AccessToken")]
// Memorándums de deuda: el de alquiler se emite desde la Situación Actual (Padrón de Tiendas) y el
// de mantenimiento desde Recibos de Mantenimiento. Inquilinos lo tenía desde antes.
[Modulo(13, 35, 1016)]
public sealed class MemorandumController : ControllerBase
{
    private readonly IMemorandumService _memorandumService;

    public MemorandumController(IMemorandumService memorandumService)
    {
        _memorandumService = memorandumService;
    }

    /// <summary>El número que le toca al próximo memorándum del año. No lo reserva: eso pasa al emitir.</summary>
    [HttpGet("next-number")]
    public async Task<ActionResult<object>> GetNextNumber([FromQuery] int? anio, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var year = anio.GetValueOrDefault(HoraPeru.Hoy().Year);
            if (year < 2000 || year > 2100)
            {
                return BadRequest(new { message = "Anio invalido." });
            }

            var (numero, texto) = await _memorandumService.ObtenerSiguienteNumeroAsync(usuarioId, empresaId, year, cancellationToken);
            return Ok(new { anio = year, numero, numeroFormateado = texto });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Vista previa de las cartas. No gasta número ni guarda nada.</summary>
    // La vista previa viaja por POST porque el cuerpo es largo, pero no graba nada: el rol de consulta también la ve (B-49).
    [ConsultaPorPost]
    [HttpPost("preview")]
    public async Task<ActionResult<MemorandumDocumentoDto>> Preview([FromBody] MemorandumPreviewRequestDto request, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        if (request is null)
        {
            return BadRequest(new { message = "Solicitud invalida." });
        }

        try
        {
            return Ok(await _memorandumService.ObtenerPreviewAsync(usuarioId, empresaId, request, cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Emite el memorándum: reserva el número y guarda lo que se imprime para poder reimprimirlo igual.</summary>
    [HttpPost("emitir")]
    public async Task<ActionResult<MemorandumDocumentoDto>> Emitir([FromBody] MemorandumPreviewRequestDto request, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        if (request is null)
        {
            return BadRequest(new { message = "Solicitud invalida." });
        }

        var usuario = User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst("username")?.Value;

        try
        {
            return Ok(await _memorandumService.EmitirAsync(usuarioId, empresaId, usuario, request, cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    /// <summary>Memorándums emitidos, el más reciente primero.</summary>
    [HttpGet("emitidos")]
    public async Task<ActionResult<IReadOnlyList<MemorandumEmisionResumenDto>>> ListarEmitidos(
        [FromQuery] int? anio, [FromQuery] string? tipo, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            return Ok(await _memorandumService.ListarEmisionesAsync(usuarioId, empresaId, anio, tipo, cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Un memorándum emitido, tal como se imprimió (para reimprimirlo).</summary>
    [HttpGet("emitidos/{id:int}")]
    public async Task<ActionResult<MemorandumDocumentoDto>> ObtenerEmitido(int id, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var documento = await _memorandumService.ObtenerEmisionAsync(usuarioId, empresaId, id, cancellationToken);
            return documento is null ? NotFound(new { message = "No se encontró el memorándum." }) : Ok(documento);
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
