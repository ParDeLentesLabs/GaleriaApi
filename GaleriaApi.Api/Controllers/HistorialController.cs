using System.Security.Claims;
using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

/// <summary>
/// Historial de un cliente o de una tienda: contratos (también los vencidos, anulados y dados de baja), cobros, cuotas,
/// descuentos y memorándums, en un solo lugar. Solo consulta; su propio módulo («Historial») decide quién lo ve.
/// </summary>
[ApiController]
[Route("api/historial")]
[Authorize(Policy = "AccessToken")]
// El módulo «Historial» (5016) es una raíz directa del menú, como Tiendas (5013) y Contratos (5014). Lo crea el arranque de la API.
[Modulo(5016)]
public sealed class HistorialController : ControllerBase
{
    private readonly IHistorialService _historialService;

    public HistorialController(IHistorialService historialService)
    {
        _historialService = historialService;
    }

    /// <summary>Busca personas (por nombre, DNI, carné o RUC) y tiendas (por código o nombre).</summary>
    [HttpGet("buscar")]
    public async Task<ActionResult<HistorialBusqueda>> Buscar([FromQuery] string? texto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            return Ok(await _historialService.BuscarAsync(usuarioId, empresaId, texto, cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>La ficha de una persona: <c>clave</c> es la que devuelve la búsqueda («D:45678901», «I:7031»…).</summary>
    [HttpGet("persona")]
    public async Task<ActionResult<HistorialPersona>> ObtenerPersona([FromQuery] string? clave, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var persona = await _historialService.ObtenerPersonaAsync(usuarioId, empresaId, clave, cancellationToken);
            return persona is null
                ? NotFound(new { message = "No se encontró a esa persona. Búsquela de nuevo por su nombre o documento." })
                : Ok(persona);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>La ficha de una tienda por su código.</summary>
    [HttpGet("tienda")]
    public async Task<ActionResult<HistorialTienda>> ObtenerTienda([FromQuery] string? codigo, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
        {
            return error;
        }

        try
        {
            var tienda = await _historialService.ObtenerTiendaAsync(usuarioId, empresaId, codigo, cancellationToken);
            return tienda is null
                ? NotFound(new { message = "No se encontró esa tienda en la galería." })
                : Ok(tienda);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    private bool TryGetContext(out int usuarioId, out int empresaId, out ActionResult error)
    {
        error = Unauthorized();
        usuarioId = 0;
        empresaId = 0;

        return int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out usuarioId)
            && int.TryParse(User.FindFirst("empresa_id")?.Value, out empresaId);
    }
}
