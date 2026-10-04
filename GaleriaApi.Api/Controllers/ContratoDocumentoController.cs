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

    [HttpPut]
    public async Task<IActionResult> Guardar([FromBody] GuardarPlantillaDto dto, CancellationToken ct)
    {
        await _svc.GuardarPlantillaAsync(EmpresaId, dto, UsuarioNombre, ct);
        return NoContent();
    }
}
