using GaleriaApi.Api.Authorization;
using System.Security.Claims;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/locales-comerciales")]
[Authorize(Policy = "AccessToken")]
// Tiendas: sus propietarios y documentos son de la pantalla de Tiendas (5013). El catálogo (código, piso, metraje, quién la
// tiene) también lo leen Ver Padrón (13) y Contratos (5014) para elegir tienda; ningún otro rol lo necesita (F-05).
[Modulo(5013)]
public sealed class LocalesComercialesController : ControllerBase
{
    private readonly ILocalComercialService _service;

    public LocalesComercialesController(ILocalComercialService service)
    {
        _service = service;
    }

    [Modulo(13, 5013, 5014)]
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<LocalComercialDto>>> GetAll(CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var items = await _service.ListarPorEmpresaAsync(usuarioId, empresaId, cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [Modulo(13, 5013, 5014)]
    [HttpGet("piso/{pisoId:int}")]
    public async Task<ActionResult<IReadOnlyList<LocalComercialDto>>> GetByPiso(int pisoId, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var items = await _service.ListarPorPisoAsync(usuarioId, empresaId, pisoId, cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [Modulo(13, 5013, 5014)]
    [HttpGet("verificar-codigo")]
    public async Task<ActionResult<LocalComercialDto?>> VerificarCodigo(
        [FromQuery] string? codigo,
        [FromQuery] int? excluirId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(codigo))
            return Ok(null);

        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var conflict = await _service.VerificarCodigoAsync(usuarioId, empresaId, codigo, excluirId, cancellationToken);
            return Ok(conflict);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [Modulo(13, 5013, 5014)]
    [HttpGet("{id:int}")]
    public async Task<ActionResult<LocalComercialDto>> GetById(int id, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var item = await _service.ObtenerPorIdAsync(usuarioId, empresaId, id, cancellationToken);
            return item is null ? NotFound() : Ok(item);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost]
    public async Task<ActionResult<LocalComercialDto>> Create([FromBody] LocalComercialSaveDto dto, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var created = await _service.CrearAsync(usuarioId, empresaId, dto, cancellationToken);
            return CreatedAtAction(nameof(GetById), new { id = created.TiendaId }, created);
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
    public async Task<ActionResult<LocalComercialDto>> Update(int id, [FromBody] LocalComercialSaveDto dto, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var updated = await _service.ActualizarAsync(usuarioId, empresaId, id, dto, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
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
            return error;

        try
        {
            var deleted = await _service.EliminarAsync(usuarioId, empresaId, id, cancellationToken);
            return deleted ? NoContent() : NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    // ── Propietarios ──────────────────────────────────────────────────────────

    [HttpGet("{id:int}/propietarios")]
    public async Task<ActionResult<IReadOnlyList<LocalComercialPropietarioDto>>> GetPropietarios(int id, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var items = await _service.ListarPropietariosAsync(usuarioId, empresaId, id, cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost("{id:int}/propietarios")]
    public async Task<ActionResult<LocalComercialPropietarioDto>> AddPropietario(int id, [FromBody] LocalComercialPropietarioSaveDto dto, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var created = await _service.AgregarPropietarioAsync(usuarioId, empresaId, id, dto, cancellationToken);
            return CreatedAtAction(nameof(GetPropietarios), new { id }, created);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPut("{id:int}/propietarios/{propietarioId:int}")]
    public async Task<ActionResult<LocalComercialPropietarioDto>> UpdatePropietario(int id, int propietarioId, [FromBody] LocalComercialPropietarioSaveDto dto, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var updated = await _service.ActualizarPropietarioAsync(usuarioId, empresaId, id, propietarioId, dto, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpDelete("{id:int}/propietarios/{propietarioId:int}")]
    public async Task<IActionResult> DeletePropietario(int id, int propietarioId, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var deleted = await _service.EliminarPropietarioAsync(usuarioId, empresaId, id, propietarioId, cancellationToken);
            return deleted ? NoContent() : NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    // ── Documentos ────────────────────────────────────────────────────────────

    [HttpGet("{id:int}/documentos")]
    public async Task<ActionResult<IReadOnlyList<TiendaDocumentoDto>>> GetDocumentos(int id, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var items = await _service.ListarDocumentosAsync(usuarioId, empresaId, id, cancellationToken);
            return Ok(items);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost("{id:int}/documentos")]
    [DisableRequestSizeLimit]
    [RequestFormLimits(MultipartBodyLengthLimit = long.MaxValue)]
    public async Task<ActionResult<TiendaDocumentoDto>> UploadDocumento(int id, IFormFile archivo, [FromForm] string tipo = "ADJUNTO", CancellationToken cancellationToken = default)
    {
        if (archivo is null || archivo.Length == 0)
            return BadRequest(new { message = "No se proporcionó ningún archivo." });

        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            await using var stream = archivo.OpenReadStream();
            var result = await _service.SubirDocumentoAsync(usuarioId, empresaId, id, stream, archivo.FileName, archivo.ContentType ?? "application/octet-stream", archivo.Length, tipo, cancellationToken);
            return Ok(result);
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

    [HttpGet("{id:int}/documentos/{docId:int}/archivo")]
    public async Task<IActionResult> GetDocumentoArchivo(int id, int docId, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var result = await _service.ObtenerArchivoAsync(usuarioId, empresaId, id, docId, cancellationToken);
            if (result is null) return NotFound();
            return File(result.Value.stream, result.Value.doc.ContentType, result.Value.doc.NombreOriginal);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpDelete("{id:int}/documentos/{docId:int}")]
    public async Task<IActionResult> DeleteDocumento(int id, int docId, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            var deleted = await _service.EliminarDocumentoAsync(usuarioId, empresaId, id, docId, cancellationToken);
            return deleted ? NoContent() : NotFound();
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
            error = Unauthorized(new { message = "Token invalido o sin empresa seleccionada." });
            return false;
        }

        return true;
    }
}
