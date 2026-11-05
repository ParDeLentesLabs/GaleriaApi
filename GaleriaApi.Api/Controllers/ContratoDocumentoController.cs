using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/padron/{padronId:int}/contrato")]
[Authorize(Policy = "AccessToken")]
// Contratos y adendas en PDF y Word. Cobranzas (13) registra, amplía y renueva contratos desde Ver Padrón: también
// los imprime (B-23).
[Modulo(13, 5014)]
public sealed class ContratoDocumentoController : ControllerBase
{
    private readonly IContratoDocumentoService _svc;

    public ContratoDocumentoController(IContratoDocumentoService svc) => _svc = svc;

    private int UsuarioId  => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private int EmpresaId  => int.Parse(User.FindFirstValue("empresa_id")!);
    private string UsuarioNombre => User.FindFirstValue(ClaimTypes.Name) ?? "";

    private const string TipoWord = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    [HttpGet("word")]
    public Task<IActionResult> DescargarWord(int padronId, CancellationToken ct)
        => Archivo(() => _svc.GenerarWordAsync(UsuarioId, EmpresaId, padronId, UsuarioNombre, ct), TipoWord, $"contrato_{padronId}.docx");

    [HttpGet("pdf")]
    public Task<IActionResult> DescargarPdf(int padronId, CancellationToken ct)
        => Archivo(() => _svc.GenerarPdfAsync(UsuarioId, EmpresaId, padronId, UsuarioNombre, ct), "application/pdf", $"contrato_{padronId}.pdf");

    /// <summary>La adenda de ampliación de plazo (POST api/padron/{id}/ampliar devuelve su id), en Word.</summary>
    [HttpGet("adenda/{ampliacionId:int}/word")]
    public Task<IActionResult> DescargarAdendaWord(int padronId, int ampliacionId, CancellationToken ct)
        => Archivo(() => _svc.GenerarAdendaWordAsync(UsuarioId, EmpresaId, padronId, ampliacionId, UsuarioNombre, ct),
                   TipoWord, $"adenda_{padronId}_{ampliacionId}.docx");

    /// <summary>La adenda de ampliación de plazo, en PDF.</summary>
    [HttpGet("adenda/{ampliacionId:int}/pdf")]
    public Task<IActionResult> DescargarAdendaPdf(int padronId, int ampliacionId, CancellationToken ct)
        => Archivo(() => _svc.GenerarAdendaPdfAsync(UsuarioId, EmpresaId, padronId, ampliacionId, UsuarioNombre, ct),
                   "application/pdf", $"adenda_{padronId}_{ampliacionId}.pdf");

    // ── documentos del contrato: versión de la plantilla y contrato firmado ─────

    /// <summary>La versión de la plantilla con que se imprime el contrato y sus archivos firmados (y los quitados).</summary>
    [HttpGet("documentos")]
    public async Task<IActionResult> Documentos(int padronId, CancellationToken ct)
    {
        try
        {
            return Ok(await _svc.ObtenerDocumentosAsync(UsuarioId, EmpresaId, padronId, ct));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Sube el contrato firmado y escaneado (PDF o foto); con ampliacionId, la adenda firmada.</summary>
    [HttpPost("firmados")]
    [RequestSizeLimit(TopePeticion)]
    [RequestFormLimits(MultipartBodyLengthLimit = TopePeticion)]
    public async Task<IActionResult> SubirFirmado(int padronId, IFormFile? archivo, [FromForm] int? ampliacionId,
        [FromForm] string? observacion, CancellationToken ct)
    {
        if (archivo is null || archivo.Length == 0)
            return BadRequest(new { message = "Elija el archivo del contrato firmado." });

        try
        {
            await using var stream = archivo.OpenReadStream();
            var dto = await _svc.SubirFirmadoAsync(UsuarioId, EmpresaId, padronId, stream, archivo.FileName, archivo.Length,
                ampliacionId, observacion, UsuarioNombre, ct);
            return Ok(dto);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>El archivo firmado, para verlo o bajarlo (también uno quitado: queda para consulta).</summary>
    [HttpGet("firmados/{archivoId:int}/archivo")]
    public async Task<IActionResult> AbrirFirmado(int padronId, int archivoId, CancellationToken ct)
    {
        try
        {
            var r = await _svc.AbrirFirmadoAsync(UsuarioId, EmpresaId, padronId, archivoId, ct);
            if (r is null) return NotFound(new { message = "No se encontró el archivo." });
            return File(r.Value.Contenido, r.Value.Archivo.ContentType, r.Value.Archivo.NombreOriginal);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>
    /// Quita un archivo firmado (subido por error, ilegible…). Lo hace la administración y pide el motivo: el archivo no se
    /// borra, queda marcado con quién, cuándo y por qué.
    /// </summary>
    [HttpPost("firmados/{archivoId:int}/quitar")]
    [SoloAdministracion("Quitar un contrato firmado lo hace la administración: el administrador de la galería o el SuperAdmin.")]
    public async Task<IActionResult> QuitarFirmado(int padronId, int archivoId, [FromBody] QuitarFirmadoDto dto, CancellationToken ct)
    {
        try
        {
            var ok = await _svc.QuitarFirmadoAsync(UsuarioId, EmpresaId, padronId, archivoId, dto?.Motivo, UsuarioNombre, ct);
            return ok ? NoContent() : NotFound(new { message = "No se encontró el archivo o ya estaba quitado." });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>20 MB del archivo más el resto del formulario.</summary>
    private const long TopePeticion = 21L * 1024 * 1024;

    private async Task<IActionResult> Archivo(Func<Task<byte[]>> generar, string tipo, string nombre)
    {
        try
        {
            return File(await generar(), tipo, nombre);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>
    /// Quién bajó cada contrato y cuándo: es control de la administración, no de quien cobra. Al subir el módulo 13 a la
    /// clase para que Cobranzas baje el contrato (B-23), esta lista le había quedado abierta (F-14).
    /// </summary>
    [HttpGet("descargas")]
    [Modulo(5014)]
    public async Task<IActionResult> ListarDescargas(int padronId, CancellationToken ct)
    {
        try
        {
            return Ok(await _svc.ListarDescargasAsync(UsuarioId, EmpresaId, padronId, ct));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }
}

[ApiController]
[Route("api/configuracion/plantilla-contrato")]
[Authorize(Policy = "AccessToken")]
public sealed class PlantillaContratoController : ControllerBase
{
    private readonly IContratoDocumentoService _svc;

    public PlantillaContratoController(IContratoDocumentoService svc) => _svc = svc;

    private int EmpresaId => int.Parse(User.FindFirstValue("empresa_id")!);
    private string UsuarioNombre => User.FindFirstValue(ClaimTypes.Name) ?? "";

    [HttpGet]
    public async Task<IActionResult> Obtener(CancellationToken ct)
    {
        var dto = await _svc.ObtenerPlantillaAsync(EmpresaId, ct);
        return Ok(dto);
    }

    /// <summary>Guarda la plantilla como versión nueva: los contratos ya registrados siguen con la suya.</summary>
    [HttpPut]
    public async Task<IActionResult> Guardar([FromBody] GuardarPlantillaDto dto, CancellationToken ct)
    {
        return Ok(await _svc.GuardarPlantillaAsync(EmpresaId, dto, UsuarioNombre, ct));
    }

    /// <summary>Las versiones de la plantilla, la más nueva primero, con cuántos contratos se imprimen con cada una.</summary>
    [HttpGet("versiones")]
    public async Task<IActionResult> Versiones(CancellationToken ct)
        => Ok(await _svc.ListarVersionesAsync(EmpresaId, ct));

    /// <summary>El texto de una versión (solo para leerlo: las versiones no se editan).</summary>
    [HttpGet("versiones/{version:int}")]
    public async Task<IActionResult> Version(int version, CancellationToken ct)
    {
        var v = await _svc.ObtenerVersionAsync(EmpresaId, version, ct);
        return v is null ? NotFound(new { message = $"No existe la versión {version}." }) : Ok(v);
    }
}
