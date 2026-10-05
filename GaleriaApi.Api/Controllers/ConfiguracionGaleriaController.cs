using GaleriaApi.Api.Authorization;
using System.Security.Claims;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/configuracion-galeria")]
[Authorize(Policy = "AccessToken")]
// Datos de la galería que se imprimen en cada comprobante: los toma el servidor al imprimir; leerlos y cambiarlos es de la
// configuración del sistema (F-05).
[Modulo(16)]
public sealed class ConfiguracionGaleriaController : ControllerBase
{
    private readonly IConfiguracionGaleriaService _service;

    public ConfiguracionGaleriaController(IConfiguracionGaleriaService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<ActionResult<ConfiguracionGaleriaDto>> Get(CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        var dto = await _service.ObtenerODefaultAsync(usuarioId, empresaId, cancellationToken);
        return Ok(dto);
    }

    [HttpPut]
    public async Task<ActionResult<ConfiguracionGaleriaDto>> Put([FromBody] ConfiguracionGaleriaSaveDto dto, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        var result = await _service.GuardarAsync(usuarioId, empresaId, dto, cancellationToken);
        return Ok(result);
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
