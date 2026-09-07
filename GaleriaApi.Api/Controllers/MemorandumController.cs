using GaleriaApi.Api.Authorization;
using System.Security.Claims;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/memorandum")]
[Authorize(Policy = "AccessToken")]
// Memorandos al inquilino.
[Modulo(1016)]
public sealed class MemorandumController : ControllerBase
{
    private readonly IMemorandumService _memorandumService;

    public MemorandumController(IMemorandumService memorandumService)
    {
        _memorandumService = memorandumService;
    }

    [HttpGet("next-number")]
    public async Task<ActionResult<object>> GetNextNumber([FromQuery] int? anio, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var year = anio.GetValueOrDefault(DateTime.Today.Year);
            if (year < 2000 || year > 2100)
            {
                return BadRequest(new { message = "Anio invalido." });
            }

            var next = await _memorandumService.ObtenerSiguienteNumeroAsync(usuarioId, empresaId, year, cancellationToken);
            return Ok(new { anio = year, numero = next, numeroFormateado = $"{year}-{next:D5}" });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost("preview")]
    public async Task<ActionResult<MemorandumPreviewResponseDto>> Preview([FromBody] MemorandumPreviewRequestDto request, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        if (request is null)
        {
            return BadRequest(new { message = "Solicitud invalida." });
        }

        if (request.R3Hasta < request.R3Desde)
        {
            return BadRequest(new { message = "R3 Hasta no puede ser menor que R3 Desde." });
        }

        try
        {
            var preview = await _memorandumService.ObtenerPreviewAsync(usuarioId, empresaId, request, cancellationToken);
            return Ok(preview);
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
