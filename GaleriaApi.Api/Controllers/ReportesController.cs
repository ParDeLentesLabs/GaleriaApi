using GaleriaApi.Api.Authorization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriaApi.Api.Controllers;

[ApiController]
[Route("api/reportes")]
[Authorize(Policy = "AccessToken")]
// Reportes.
[Modulo(38)]
public sealed class ReportesController : ControllerBase
{
    private readonly IReportesService _service;
    public ReportesController(IReportesService service) => _service = service;

    /// <summary>Movimiento de Caja (ingresos del periodo).</summary>
    [HttpGet("movimiento-caja")]
    public async Task<ActionResult<IReadOnlyList<MovimientoCajaDto>>> MovimientoCaja(
        [FromQuery] string? fechaDesde,
        [FromQuery] string? fechaHasta,
        [FromQuery] string? grupo,
        CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        return Ok(await _service.ObtenerMovimientoCajaAsync(empresaId, fechaDesde, fechaHasta, grupo, ct));
    }

    /// <summary>
    /// Caja completa (FoxPro «Movimiento de Caja»): ingresos y salidas por moneda, saldo
    /// anterior y saldo corrido. Los dólares que el inquilino pagó en soles entran en soles.
    /// </summary>
    [HttpGet("caja")]
    public async Task<ActionResult<CajaReporteDto>> Caja(
        [FromQuery] string? fechaDesde,
        [FromQuery] string? fechaHasta,
        [FromQuery] string? grupo,
        [FromQuery] string? concepto,
        [FromQuery] bool incluirAnulados = false,
        [FromQuery] bool saldoAnteriorEnCero = false,
        CancellationToken ct = default)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try
        {
            return Ok(await _service.ObtenerCajaAsync(
                empresaId, fechaDesde, fechaHasta, grupo, concepto, incluirAnulados, saldoAnteriorEnCero, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Listado de recibos anulados. Es un reporte de auditoría: lo pide su propio módulo (Recibos Anulados), no cualquiera de Reportes.</summary>
    [HttpGet("recibos-anulados")]
    [Modulo(4016)]
    public async Task<ActionResult<IReadOnlyList<ReciboAnuladoDto>>> RecibosAnulados(
        [FromQuery] string? fechaDesde,
        [FromQuery] string? fechaHasta,
        CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        return Ok(await _service.ObtenerRecibosAnuladosAsync(empresaId, fechaDesde, fechaHasta, ct));
    }

    /// <summary>
    /// Cobros contra anulados (reporte «Cobros y Anulaciones»): de lo cobrado en el período, cuánto se anuló, por día, concepto y cajero, y qué
    /// anulados volvieron a cobrarse. El período es el de la fecha del recibo; sin fechas, el mes en curso. Reporte de auditoría: lo
    /// pide su propio módulo (Cobros y Anulaciones).
    /// </summary>
    [HttpGet("cobros-anulaciones")]
    [Modulo(4028)]
    public async Task<ActionResult<CobrosAnulacionesDto>> CobrosAnulaciones(
        [FromQuery] string? fechaDesde,
        [FromQuery] string? fechaHasta,
        [FromQuery] string? grupo,
        [FromQuery] string? usuario,
        [FromQuery] string? tienda,
        CancellationToken ct)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        return Ok(await _service.ObtenerCobrosAnulacionesAsync(empresaId, fechaDesde, fechaHasta, grupo, usuario, tienda, ct));
    }

    /// <summary>Fechas de vencimiento de contratos/padron.</summary>
    [HttpGet("fechas-vencimiento")]
    public async Task<ActionResult<IReadOnlyList<FechaVencimientoDto>>> FechasVencimiento(
        [FromQuery] int? diasAnticipacion,
        [FromQuery] bool soloProximos = true,
        CancellationToken ct = default)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        return Ok(await _service.ObtenerFechasVencimientoAsync(empresaId, diasAnticipacion, soloProximos, ct));
    }

    /// <summary>Egresos del año agrupados por concepto (como el acumulado de FoxPro).</summary>
    [HttpGet("acumulado-egresos/conceptos")]
    public async Task<ActionResult<IReadOnlyList<AcumuladoConceptoDto>>> AcumuladoEgresosConceptos(
        [FromQuery] int anio,
        [FromQuery] string? grupo = null,
        [FromQuery] string? desde = null,
        [FromQuery] string? hasta = null,
        CancellationToken ct = default)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try { return Ok(await _service.ObtenerAcumuladoEgresosConceptoAsync(empresaId, anio, grupo, ct, desde, hasta)); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
    }

    /// <summary>Vencimientos mensuales de alquiler («ALQUILERES» de FoxPro).</summary>
    [HttpGet("vencimientos-alquiler")]
    public async Task<ActionResult<IReadOnlyList<VencimientoAlquilerDto>>> VencimientosAlquiler(
        [FromQuery] int dias = 30,
        [FromQuery] bool incluirPagados = false,
        CancellationToken ct = default)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        return Ok(await _service.ObtenerVencimientosAlquilerAsync(empresaId, dias, incluirPagados, ct));
    }

    /// <summary>Detallado de gastos (egresos).</summary>
    [HttpGet("detalle-gastos")]
    public async Task<ActionResult<IReadOnlyList<DetalleGastoDto>>> DetalleGastos(
        [FromQuery] string? fechaDesde,
        [FromQuery] string? fechaHasta,
        CancellationToken ct = default)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        return Ok(await _service.ObtenerDetalleGastosAsync(empresaId, fechaDesde, fechaHasta, ct));
    }

    /// <summary>Deudas de mantenimiento pendientes.</summary>
    [HttpGet("deudas-mantenimiento")]
    public async Task<ActionResult<IReadOnlyList<DeudaMantenimientoDto>>> DeudasMantenimiento(
        [FromQuery] string? piso,
        [FromQuery] bool incluirPorVencer = false,
        CancellationToken ct = default)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        return Ok(await _service.ObtenerDeudasMantenimientoAsync(empresaId, piso, incluirPorVencer, ct));
    }

    /// <summary>Reporte de egresos de caja (Op=EC).</summary>
    [HttpGet("egreso-caja")]
    public async Task<ActionResult<IReadOnlyList<MovimientoCajaDto>>> EgresoCaja(
        [FromQuery] string? fechaDesde,
        [FromQuery] string? fechaHasta,
        [FromQuery] string? concepto,
        CancellationToken ct = default)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        return Ok(await _service.ObtenerEgresoCajaAsync(empresaId, fechaDesde, fechaHasta, concepto, ct));
    }

    /// <summary>Acumulado de ingresos agrupado por mes y grupo (FoxPro: acumulado_in.scx).</summary>
    [HttpGet("acumulado-ingresos")]
    public async Task<ActionResult<IReadOnlyList<AcumuladoMesDto>>> AcumuladoIngresos(
        [FromQuery] int? anio,
        [FromQuery] string? desde = null,
        [FromQuery] string? hasta = null,
        CancellationToken ct = default)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try { return Ok(await _service.ObtenerAcumuladoIngresosAsync(empresaId, anio, ct, desde, hasta)); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
    }

    /// <summary>
    /// P-06/P-07: «Deuda y cobranza por mes». Lo generado y lo cobrado por mes de la cuota y concepto, y lo que entró a caja
    /// en el mes por concepto; con tienda, también cuota por cuota con recibos y fecha de cancelación (FoxPro rdeuda).
    /// </summary>
    [HttpGet("deuda-cobranza")]
    [Modulo(4029)]
    public async Task<ActionResult<DeudaCobranzaAnualDto>> DeudaCobranza(
        [FromQuery] int? anio,
        [FromQuery] string? tienda,
        [FromQuery] int? reg,
        [FromQuery] string? grupo,
        CancellationToken ct = default)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try
        {
            return Ok(await _service.ObtenerDeudaCobranzaAnualAsync(empresaId, anio, tienda, reg, grupo, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Acumulado de egresos agrupado por mes y grupo (FoxPro: acumulado.scx).</summary>
    [HttpGet("acumulado-egresos")]
    public async Task<ActionResult<IReadOnlyList<AcumuladoMesDto>>> AcumuladoEgresos(
        [FromQuery] int? anio,
        [FromQuery] string? desde = null,
        [FromQuery] string? hasta = null,
        CancellationToken ct = default)
    {
        if (!TryGetEmpresaId(out var empresaId)) return Unauthorized();
        try { return Ok(await _service.ObtenerAcumuladoEgresosAsync(empresaId, anio, ct, desde, hasta)); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
    }

    private bool TryGetEmpresaId(out int empresaId)
    {
        empresaId = 0;
        return int.TryParse(User.FindFirst("empresa_id")?.Value, out empresaId);
    }
}
