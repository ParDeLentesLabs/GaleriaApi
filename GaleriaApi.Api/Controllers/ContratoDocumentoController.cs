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
// Contratos en PDF y Word.
[Modulo(5014)]
public sealed class ContratoDocumentoController : ControllerBase
{
    private readonly IContratoDocumentoService _svc;

    public ContratoDocumentoController(IContratoDocumentoService svc) => _svc = svc;

    private int UsuarioId  => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private int EmpresaId  => int.Parse(User.FindFirstValue("empresa_id")!);
    private string UsuarioNombre => User.FindFirstValue(ClaimTypes.Name) ?? "";

    [HttpGet("word")]
    public async Task<IActionResult> DescargarWord(int padronId, CancellationToken ct)
    {
        var bytes = await _svc.GenerarWordAsync(UsuarioId, EmpresaId, padronId, UsuarioNombre, ct);
        return File(bytes,
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            $"contrato_{padronId}.docx");
    }

    [HttpGet("pdf")]
    public async Task<IActionResult> DescargarPdf(int padronId, CancellationToken ct)
    {
        var bytes = await _svc.GenerarPdfAsync(UsuarioId, EmpresaId, padronId, UsuarioNombre, ct);
        return File(bytes, "application/pdf", $"contrato_{padronId}.pdf");
    }

    [HttpGet("descargas")]
    public async Task<IActionResult> ListarDescargas(int padronId, CancellationToken ct)
    {
        var list = await _svc.ListarDescargasAsync(UsuarioId, EmpresaId, padronId, ct);
        return Ok(list);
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
