using System.Security.Claims;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/deudas")]
[Authorize(Policy = "AccessToken")]
public sealed class DeudasController : ControllerBase
{
    private readonly IDeudaService _deudaService;

    public DeudasController(IDeudaService deudaService)
    {
        _deudaService = deudaService;
    }

    [HttpPost("alquiler")]
    public async Task<ActionResult> GenerarAlquiler([FromBody] GenerarDeudasDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        if (dto is null || dto.Lineas.Count == 0)
            return BadRequest(new { message = "Debe incluir al menos una línea de deuda." });

        try
        {
            var count = await _deudaService.GenerarDeudasAlquilerAsync(usuarioId, empresaId, dto, cancellationToken);
            return Ok(new { insertadas = count, message = $"Se generaron {count} deuda(s) correctamente." });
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

    private bool TryGetContext(out int usuarioId, out int empresaId, out ActionResult error)
    {
        usuarioId = 0;
        empresaId = 0;
        error = Unauthorized();

        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var empresaIdClaim = User.FindFirst("empresa_id")?.Value;

        if (!int.TryParse(userIdClaim, out usuarioId) || !int.TryParse(empresaIdClaim, out empresaId))
            return false;

        return true;
    }
}
