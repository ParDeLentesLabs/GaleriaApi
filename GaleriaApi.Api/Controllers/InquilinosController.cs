using GaleriaApi.Api.Authorization;
using System.Security.Claims;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/inquilinos")]
[Authorize(Policy = "AccessToken")]
// Los datos del inquilino (documento, teléfonos, dirección) los leen Inquilinos (1016), Contratos (5014) y Ver Padrón (13) para
// elegirlo; escribir es de Inquilinos. Los demás roles no los necesitan (F-05).
[Modulo(1016)]
public sealed class InquilinosController : ControllerBase
{
    private readonly IInquilinoService _inquilinoService;

    public InquilinosController(IInquilinoService inquilinoService)
    {
        _inquilinoService = inquilinoService;
    }

    [Modulo(13, 1016, 5014)]
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<InquilinoDto>>> GetByEmpresa(CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var items = await _inquilinoService.ListarPorEmpresaAsync(usuarioId, empresaId, cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [Modulo(13, 1016, 5014)]
    [HttpGet("{inquilinoId:int}")]
    public async Task<ActionResult<InquilinoDto>> GetById(int inquilinoId, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var item = await _inquilinoService.ObtenerPorIdAsync(usuarioId, empresaId, inquilinoId, cancellationToken);
            if (item is null)
                return NotFound(new { message = "Inquilino no encontrado." });

            return Ok(item);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost]
    public async Task<ActionResult> Create([FromBody] InquilinoSaveDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        try
        {
            var id = await _inquilinoService.CrearAsync(usuarioId, empresaId, dto, cancellationToken);
            return Ok(new { id });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost("sync-from-padron")]
    public async Task<ActionResult> SyncFromPadron(CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var created = await _inquilinoService.SincronizarDesdePadronAsync(usuarioId, empresaId, cancellationToken);
            return Ok(new { created, message = $"Se sincronizaron {created} inquilinos desde padrón." });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPut("{inquilinoId:int}")]
    public async Task<ActionResult> Update(int inquilinoId, [FromBody] InquilinoSaveDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        try
        {
            var updated = await _inquilinoService.ActualizarAsync(usuarioId, empresaId, inquilinoId, dto, cancellationToken);
            if (!updated)
                return NotFound(new { message = "Inquilino no encontrado." });

            return Ok(new { success = true });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpDelete("{inquilinoId:int}")]
    public async Task<ActionResult> Delete(int inquilinoId, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var deleted = await _inquilinoService.EliminarAsync(usuarioId, empresaId, inquilinoId, cancellationToken);
            if (!deleted)
                return NotFound(new { message = "Inquilino no encontrado." });

            return Ok(new { success = true });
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
            return false;

        return true;
    }
}
