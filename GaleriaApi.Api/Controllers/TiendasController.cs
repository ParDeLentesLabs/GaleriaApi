using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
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
        var tiendas = await _tiendaService.GetAllAsync(cancellationToken);
        return Ok(tiendas);
    }
}
