using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/salud-sistema")]
[Authorize(Policy = "AccessToken")]
// Estado del servidor y de la base de datos.
[Modulo(11)]
public sealed class SaludSistemaController : ControllerBase
{
    private readonly ISaludSistemaService _service;

    public SaludSistemaController(ISaludSistemaService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<ActionResult<SaludSistemaDto>> Get(CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirst("empresa_id")?.Value, out var empresaId))
            return Unauthorized();

        var dto = await _service.ObtenerAsync(empresaId, cancellationToken);
        return Ok(dto);
    }
}
