using GaleriaApi.Api.Authorization;
using System.Security.Claims;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/pisos-edificio")]
[Authorize(Policy = "AccessToken")]
// Los pisos alimentan selectores de casi todas las pantallas.
[LecturaLibre]
[Modulo(20)]
public sealed class PisosEdificioController : ControllerBase
{
    private readonly IPisoService _pisoService;

    public PisosEdificioController(IPisoService pisoService)
    {
        _pisoService = pisoService;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PisoDto>>> GetByEmpresa(CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var pisos = await _pisoService.ListarPorEmpresaAsync(usuarioId, empresaId, cancellationToken);
            return Ok(pisos);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpGet("galeria/{galeriaId:int}")]
    public async Task<ActionResult<IReadOnlyList<PisoDto>>> GetByGaleria(int galeriaId, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        if (galeriaId != empresaId)
        {
            return Forbid();
        }

        try
        {
            var pisos = await _pisoService.ListarPorEmpresaAsync(usuarioId, empresaId, cancellationToken);
            return Ok(pisos);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<PisoDto>> GetById(int id, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var piso = await _pisoService.ObtenerPorIdAsync(usuarioId, empresaId, id, cancellationToken);
            return piso is null ? NotFound() : Ok(piso);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost]
    public async Task<ActionResult<PisoDto>> Create([FromBody] PisoCreateRequestDto request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var piso = await _pisoService.CrearAsync(usuarioId, empresaId, request, cancellationToken);
            return Ok(piso);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<PisoDto>> Update(int id, [FromBody] PisoUpdateRequestDto request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var piso = await _pisoService.ActualizarAsync(usuarioId, empresaId, id, request, cancellationToken);
            return Ok(piso);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var deleted = await _pisoService.EliminarAsync(usuarioId, empresaId, id, cancellationToken);
            return deleted ? NoContent() : NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost("batch")]
    public async Task<ActionResult<IReadOnlyList<PisoDto>>> CreateBatch([FromBody] PisoBatchCreateRequestDto request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        if (request.GaleriaId.HasValue && request.GaleriaId.Value != empresaId)
        {
            return Forbid();
        }

        try
        {
            var pisos = await _pisoService.CrearRangoAsync(usuarioId, empresaId, request, cancellationToken);
            return Ok(pisos);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (InvalidOperationException ex)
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
        {
            return false;
        }

        return true;
    }
}
