using GaleriaApi.Api.Authorization;
using System.Security.Claims;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/deudas")]
[Authorize(Policy = "AccessToken")]
// Generacion de deudas: alquiler, varias y energia. Los arbitrios tienen su propio
// controlador (ArbitriosController), que guarda el historico de cada generacion.
[Modulo(25, 26, 27, 28)]
public sealed class DeudasController : ControllerBase
{
    private readonly IDeudaService _deudaService;

    public DeudasController(IDeudaService deudaService)
    {
        _deudaService = deudaService;
    }

    [HttpPost("alquiler")]
    public async Task<ActionResult> GenerarAlquiler([FromBody] GenerarDeudasDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        if (dto is null || dto.Lineas.Count == 0)
            return BadRequest(new { message = "Debe incluir al menos una línea de deuda." });

        try
        {
            var (insertadas, omitidas, fueraDeContrato) = await _deudaService.GenerarDeudasAlquilerAsync(usuarioId, empresaId, dto, cancellationToken);

            var partes = new List<string> { $"Se generaron {insertadas} deuda(s)." };
            if (omitidas > 0)
                partes.Add($"Se omitieron {omitidas} porque ya existía la cuota de ese mes.");
            if (fueraDeContrato > 0)
                partes.Add($"Se descartaron {fueraDeContrato} por estar fuera del periodo del contrato: para ampliar el plazo hay que renovar el contrato.");

            return Ok(new { insertadas, omitidas, fueraDeContrato, message = string.Join(" ", partes) });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("varias")]
    public async Task<ActionResult> GenerarVarias([FromBody] GenerarDeudasVariasDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out _, out var empresaId, out var error))
            return error;

        if (dto is null)
            return BadRequest(new { message = "Datos requeridos." });

        try
        {
            var count = await _deudaService.GenerarDeudasVariasAsync(empresaId, dto, cancellationToken);
            return Ok(new { insertadas = count, message = $"Se generaron {count} deuda(s) varias correctamente." });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // Eliminación de Recibos Generados (módulo 17, de configuración: solo lo ve el SuperAdmin).
    // Antes bastaba cualquiera de los módulos de generación, aunque el menú no la mostrara.
    [Modulo(17)]
    [HttpGet("ctacte/buscar")]
    public async Task<ActionResult> BuscarCtaCteRango(
        [FromQuery] string reciboDesde,
        [FromQuery] string reciboHasta,
        CancellationToken cancellationToken)
    {
        if (!TryGetContext(out _, out var empresaId, out var error))
            return error;

        if (string.IsNullOrWhiteSpace(reciboDesde) || string.IsNullOrWhiteSpace(reciboHasta))
            return BadRequest(new { message = "Debe indicar reciboDesde y reciboHasta." });

        var rows = await _deudaService.BuscarCtaCteRangoAsync(empresaId, reciboDesde.Trim(), reciboHasta.Trim(), cancellationToken);
        return Ok(rows);
    }

    [Modulo(17)]
    [HttpDelete("ctacte")]
    public async Task<ActionResult> EliminarCtaCte([FromBody] EliminarCtaCteDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out _, out var empresaId, out var error))
            return error;

        if (dto is null || dto.Ids.Count == 0)
            return BadRequest(new { message = "Debe enviar al menos un Id a eliminar." });

        try
        {
            var r = await _deudaService.EliminarCtaCteAsync(empresaId, dto.Ids, cancellationToken);
            var message = $"Se eliminaron {r.Eliminados} recibo(s).";
            if (r.CuotasEliminadas > 0)
                message += $" También se quitaron {r.CuotasEliminadas} deuda(s) de Cobranza"
                         + (r.SaldoRevertido > 0 ? $" y S/ {r.SaldoRevertido:N2} del saldo de mantenimiento." : ".");
            return Ok(new
            {
                eliminados = r.Eliminados,
                cuotasEliminadas = r.CuotasEliminadas,
                saldoRevertido = r.SaldoRevertido,
                message,
            });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    private bool TryGetContext(out int usuarioId, out int empresaId, out ActionResult error)
    {
        usuarioId = 0;
        empresaId = 0;
        error = Unauthorized();

        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var empresaIdClaim = User.FindFirst("empresa_id")?.Value;

        if (!int.TryParse(userIdClaim, out usuarioId) || !int.TryParse(empresaIdClaim, out empresaId))
            return false;

        return true;
    }
}
