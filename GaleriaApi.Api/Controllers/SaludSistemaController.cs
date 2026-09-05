using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/salud-sistema")]
[Authorize(Policy = "AccessToken")]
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
