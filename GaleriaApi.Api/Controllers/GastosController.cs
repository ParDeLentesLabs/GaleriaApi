using GaleriaApi.Api.Authorization;
using System.Security.Claims;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/gastos")]
[Authorize(Policy = "AccessToken")]
// Gastos.
[Modulo(32)]
public sealed class GastosController : ControllerBase
{
    private readonly IGastosService _service;

    public GastosController(IGastosService service)
    {
        _service = service;
    }

    /// <summary>Lista de tipos de documento (Comprobante) para la empresa.</summary>
    [HttpGet("comprobantes")]
    public async Task<ActionResult<IReadOnlyList<string>>> GetComprobantes(CancellationToken ct)
    {
        if (!TryGetContext(out var _, out var empresaId, out var error)) return error;
        var items = await _service.ObtenerTiposDocumentoAsync(empresaId, ct);
        return Ok(items);
    }

    /// <summary>Busca un gasto por documento + recibo (Op='E').</summary>
    [HttpGet]
    public async Task<ActionResult<GastoDto>> GetGasto(
        [FromQuery] string documento,
        [FromQuery] string recibo,
        CancellationToken ct)
    {
        if (!TryGetContext(out var _, out var empresaId, out var error)) return error;
        if (string.IsNullOrWhiteSpace(documento) || string.IsNullOrWhiteSpace(recibo))
            return BadRequest(new { message = "Los parámetros 'documento' y 'recibo' son obligatorios." });

        var gasto = await _service.ObtenerGastoAsync(empresaId, documento, recibo, ct);
        if (gasto == null) return NotFound(new { message = "No se encontró el registro." });
        return Ok(gasto);
    }

    /// <summary>Busca el nombre del proveedor/afiliado por DNI.</summary>
    [HttpGet("afiliado/{dni}")]
    public async Task<ActionResult<object>> GetAfiliado(string dni, CancellationToken ct)
    {
        if (!TryGetContext(out var _, out var empresaId, out var error)) return error;
        if (string.IsNullOrWhiteSpace(dni))
            return BadRequest(new { message = "El DNI es obligatorio." });

        var afiliado = await _service.ObtenerAfiliadoPorDniAsync(empresaId, dni.Trim(), ct);
        return Ok(new { afiliado });
    }

    /// <summary>Crea o actualiza un gasto (Op='E') en Movimiento.</summary>
    [HttpPost]
    public async Task<ActionResult<GastoDto>> GrabarGasto(
        [FromBody] GrabarGastoDto dto,
        CancellationToken ct)
    {
        if (!TryGetContext(out var _, out var empresaId, out var error)) return error;
        var usuario = User.FindFirst(ClaimTypes.Name)?.Value
                   ?? User.FindFirst("username")?.Value
                   ?? "sistema";
        try
        {
            var result = await _service.GrabarGastoAsync(empresaId, dto, usuario, ct);
            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Elimina un gasto por documento + recibo (Op='E'). Solo la administración.</summary>
    [HttpDelete]
    [SoloAdministracion("Eliminar un gasto lo hace la administración: el administrador de la galería o el SuperAdmin.")]
    public async Task<IActionResult> EliminarGasto(
        [FromQuery] string documento,
        [FromQuery] string recibo,
        CancellationToken ct)
    {
        if (!TryGetContext(out var _, out var empresaId, out var error)) return error;
        if (string.IsNullOrWhiteSpace(documento) || string.IsNullOrWhiteSpace(recibo))
            return BadRequest(new { message = "Los parámetros 'documento' y 'recibo' son obligatorios." });
        try
        {
            var eliminado = await _service.EliminarGastoAsync(empresaId, documento, recibo, ct);
            if (!eliminado)
                return NotFound(new { message = $"No se encontro el gasto {documento} N° {recibo}." });

            return NoContent();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    private bool TryGetContext(out int usuarioId, out int empresaId, out ActionResult error)
    {
        usuarioId = 0; empresaId = 0; error = Unauthorized();
        var uid = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var eid = User.FindFirst("empresa_id")?.Value;
        if (!int.TryParse(uid, out usuarioId) || !int.TryParse(eid, out empresaId)) return false;
        return true;
    }
}
