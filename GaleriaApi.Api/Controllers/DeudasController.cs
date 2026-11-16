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
// Generacion de deudas de alquiler (modulo 25) y varias (26). Energia y arbitrios tienen su
// propio controlador. Antes la clase aceptaba cualquiera de los modulos 25-28, asi que un rol
// con solo Energia o Arbitrios podia generar alquiler y deudas varias por la API: cada accion
// pide ahora el modulo de su pantalla (el del metodo reemplaza al de la clase).
[Modulo(25)]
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

    /// <summary>
    /// Cuotas de alquiler ya generadas del contrato, con lo cobrado de cada una. FoxPro las
    /// cargaba en la grilla al elegir el contrato; la web solo avisaba al guardar que se omitían.
    /// </summary>
    [HttpGet("alquiler/cuotas")]
    public async Task<ActionResult> ListarCuotasAlquiler(
        [FromQuery] string tienda,
        [FromQuery] int reg,
        CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            return Ok(await _deudaService.ListarCuotasAlquilerAsync(usuarioId, empresaId, tienda, reg, cancellationToken));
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

    /// <summary>
    /// Corrige importe, moneda o vencimiento de cuotas pendientes (cambio de renta, importe mal
    /// digitado). En FoxPro se reabría el contrato y se volvía a grabar el cronograma.
    /// </summary>
    [HttpPut("alquiler/cuotas")]
    public async Task<ActionResult> ModificarCuotasAlquiler(
        [FromBody] ModificarCuotasAlquilerDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        if (dto is null || dto.Cuotas.Count == 0)
            return BadRequest(new { message = "No hay cuotas que cambiar." });

        try
        {
            var modificadas = await _deudaService.ModificarCuotasAlquilerAsync(usuarioId, empresaId, dto, cancellationToken);
            return Ok(new { modificadas, message = $"Se corrigieron {modificadas} cuota(s)." });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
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

    /// <summary>
    /// Borra cuotas pendientes (baja anticipada, mes de gracia). Las que tienen cobros o
    /// descuento no se tocan: primero se anula el cobro o se quita el descuento.
    /// </summary>
    [HttpDelete("alquiler/cuotas")]
    public async Task<ActionResult> EliminarCuotasAlquiler(
        [FromBody] EliminarCuotasAlquilerDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        if (dto is null || dto.Ids.Count == 0)
            return BadRequest(new { message = "Elija al menos una cuota para eliminar." });

        try
        {
            var eliminadas = await _deudaService.EliminarCuotasAlquilerAsync(usuarioId, empresaId, dto.Ids, cancellationToken);
            return Ok(new { eliminadas, message = $"Se eliminaron {eliminadas} cuota(s)." });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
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

    [Modulo(26)]
    [HttpPost("varias")]
    public async Task<ActionResult> GenerarVarias([FromBody] GenerarDeudasVariasDto dto, CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        if (dto is null)
            return BadRequest(new { message = "Datos requeridos." });

        try
        {
            var r = await _deudaService.GenerarDeudasVariasAsync(usuarioId, empresaId, dto, cancellationToken);
            var message = r.Insertadas > 0
                ? $"Se generaron {r.Insertadas} deuda(s)."
                : "No se generó ninguna deuda.";
            if (r.Omitidas > 0)
                message += $" Se omitieron {r.Omitidas} porque ya tenían ese cargo en el mes.";
            return Ok(new { insertadas = r.Insertadas, omitidas = r.Omitidas, detalle = r.Detalle, message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            // Otra persona generando el mismo concepto y mes (candado).
            return Conflict(new { message = ex.Message });
        }
    }

    /// <summary>Conceptos de cobro y si se generan aquí (los que tienen pantalla propia, no).</summary>
    [Modulo(26)]
    [HttpGet("varias/conceptos")]
    public async Task<ActionResult> ConceptosVarias(CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            return Ok(await _deudaService.ListarConceptosDeudasVariasAsync(usuarioId, empresaId, cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>
    /// Tiendas del rango que recibirían el cargo. FoxPro mostraba esta lista (BROWSE) antes de
    /// grabar; la web generaba al primer clic.
    /// </summary>
    [Modulo(26)]
    [HttpGet("varias/tiendas")]
    public async Task<ActionResult> TiendasVarias(
        [FromQuery] string cconcepto,
        [FromQuery] string tiendaDe,
        [FromQuery] string tiendaA,
        [FromQuery] int mes,
        [FromQuery] int anno,
        CancellationToken cancellationToken)
    {
        if (!TryGetContext(out var usuarioId, out var empresaId, out var error))
            return error;

        try
        {
            return Ok(await _deudaService.VistaPreviaDeudasVariasAsync(
                usuarioId, empresaId, cconcepto, tiendaDe, tiendaA, mes, anno, cancellationToken));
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
