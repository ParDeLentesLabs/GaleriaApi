using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IReportesRepository
{
    Task<IReadOnlyList<MovimientoCajaDto>> ObtenerMovimientoCajaAsync(
        int empresaId, DateTime? fechaDesde, DateTime? fechaHasta, string? grupo, CancellationToken ct = default);

    /// <summary>Caja completa: ingresos y salidas por moneda con saldo anterior.</summary>
    Task<CajaReporteDto> ObtenerCajaAsync(
        int empresaId, DateTime? fechaDesde, DateTime? fechaHasta, string? grupo, string? concepto,
        bool incluirAnulados, bool saldoAnteriorEnCero, CancellationToken ct = default);

    Task<IReadOnlyList<ReciboAnuladoDto>> ObtenerRecibosAnuladosAsync(
        int empresaId, DateTime? fechaDesde, DateTime? fechaHasta, CancellationToken ct = default);

    /// <summary>
    /// Los cobros del período (por fecha del recibo) con su estado de anulación, y las anulaciones hechas en el período por día. Lo resume
    /// <c>CobrosAnulacionesCalculo</c>.
    /// </summary>
    Task<CruceDatosDto> ObtenerCruceCobrosAnulacionesAsync(
        int empresaId, DateTime desde, DateTime hasta, string? grupo, string? usuario, string? tienda, CancellationToken ct = default);

    /// <summary>Egresos del año agrupados por concepto.</summary>
    Task<IReadOnlyList<AcumuladoConceptoDto>> ObtenerAcumuladoEgresosConceptoAsync(
        int empresaId, int anio, string? grupo, CancellationToken ct = default, DateTime? desde = null, DateTime? hasta = null);

    /// <summary>Vencimientos mensuales de alquiler dentro del horizonte de días elegido.</summary>
    Task<IReadOnlyList<VencimientoAlquilerDto>> ObtenerVencimientosAlquilerAsync(
        int empresaId, int dias, bool incluirPagados, CancellationToken ct = default);

    Task<IReadOnlyList<FechaVencimientoDto>> ObtenerFechasVencimientoAsync(
        int empresaId, int? diasAnticipacion, bool soloProximos, CancellationToken ct = default);

    Task<IReadOnlyList<DetalleGastoDto>> ObtenerDetalleGastosAsync(
        int empresaId, DateTime? fechaDesde, DateTime? fechaHasta, CancellationToken ct = default);

    Task<IReadOnlyList<DeudaMantenimientoDto>> ObtenerDeudasMantenimientoAsync(
        int empresaId, string? piso, bool incluirPorVencer, CancellationToken ct = default);

    Task<IReadOnlyList<MovimientoCajaDto>> ObtenerEgresoCajaAsync(
        int empresaId, DateTime? fechaDesde, DateTime? fechaHasta, string? concepto, CancellationToken ct = default);

    Task<IReadOnlyList<AcumuladoMesDto>> ObtenerAcumuladoIngresosAsync(
        int empresaId, int anio, CancellationToken ct = default, DateTime? desde = null, DateTime? hasta = null);

    /// <summary>P-06/P-07: deuda generada y cobrada por mes y concepto; con tienda, también cuota por cuota.</summary>
    Task<DeudaCobranzaAnualDto> ObtenerDeudaCobranzaAnualAsync(
        int empresaId, int anio, string? tienda, int? reg, string? grupo, CancellationToken ct = default);

    Task<IReadOnlyList<AcumuladoMesDto>> ObtenerAcumuladoEgresosAsync(
        int empresaId, int anio, CancellationToken ct = default, DateTime? desde = null, DateTime? hasta = null);
}
