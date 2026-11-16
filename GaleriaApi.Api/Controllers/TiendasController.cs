using GaleriaApi.Api.Authorization;
using System.Security.Claims;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "AccessToken")]
// Elegir tienda hace falta en cobranzas, contratos y reportes.
[LecturaLibre]
[Modulo(5013)]
public sealed class TiendasController : ControllerBase
{
    private readonly ITiendaService _tiendaService;

    public TiendasController(ITiendaService tiendaService)
    {
        _tiendaService = tiendaService;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirst("empresa_id")?.Value, out var empresaId))
            return Unauthorized();
        var tiendas = await _tiendaService.GetAllAsync(empresaId, cancellationToken);
        return Ok(tiendas);
    }
}
