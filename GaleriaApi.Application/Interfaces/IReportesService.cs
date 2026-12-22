using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IReportesService
{
    Task<IReadOnlyList<MovimientoCajaDto>> ObtenerMovimientoCajaAsync(
        int empresaId, string? fechaDesde, string? fechaHasta, string? grupo, CancellationToken ct = default);

    Task<CajaReporteDto> ObtenerCajaAsync(
        int empresaId, string? fechaDesde, string? fechaHasta, string? grupo, string? concepto,
        bool incluirAnulados, bool saldoAnteriorEnCero, CancellationToken ct = default);

    Task<IReadOnlyList<ReciboAnuladoDto>> ObtenerRecibosAnuladosAsync(
        int empresaId, string? fechaDesde, string? fechaHasta, CancellationToken ct = default);

    /// <summary>
    /// Cobros contra anulados de un período: cuánto se cobró, cuánto se anuló, por día, concepto y cajero, y qué anulados volvieron a cobrarse.
    /// Sin fechas: el mes en curso (Lima).
    /// </summary>
    Task<CobrosAnulacionesDto> ObtenerCobrosAnulacionesAsync(
        int empresaId, string? fechaDesde, string? fechaHasta, string? grupo, string? usuario, string? tienda, CancellationToken ct = default);

    /// <summary>Egresos del año agrupados por concepto.</summary>
    Task<IReadOnlyList<AcumuladoConceptoDto>> ObtenerAcumuladoEgresosConceptoAsync(
        int empresaId, int anio, string? grupo, CancellationToken ct = default, string? desde = null, string? hasta = null);

    /// <summary>Vencimientos mensuales de alquiler dentro del horizonte de días elegido.</summary>
    Task<IReadOnlyList<VencimientoAlquilerDto>> ObtenerVencimientosAlquilerAsync(
        int empresaId, int dias, bool incluirPagados, CancellationToken ct = default);

    Task<IReadOnlyList<FechaVencimientoDto>> ObtenerFechasVencimientoAsync(
        int empresaId, int? diasAnticipacion, bool soloProximos, CancellationToken ct = default);

    Task<IReadOnlyList<DetalleGastoDto>> ObtenerDetalleGastosAsync(
        int empresaId, string? fechaDesde, string? fechaHasta, CancellationToken ct = default);

    Task<IReadOnlyList<DeudaMantenimientoDto>> ObtenerDeudasMantenimientoAsync(
        int empresaId, string? piso, bool incluirPorVencer, CancellationToken ct = default);

    Task<IReadOnlyList<MovimientoCajaDto>> ObtenerEgresoCajaAsync(
        int empresaId, string? fechaDesde, string? fechaHasta, string? concepto, CancellationToken ct = default);

    Task<IReadOnlyList<AcumuladoMesDto>> ObtenerAcumuladoIngresosAsync(
        int empresaId, int? anio, CancellationToken ct = default, string? desde = null, string? hasta = null);

    Task<DeudaCobranzaAnualDto> ObtenerDeudaCobranzaAnualAsync(
        int empresaId, int? anio, string? tienda, int? reg, string? grupo, CancellationToken ct = default);

    Task<IReadOnlyList<AcumuladoMesDto>> ObtenerAcumuladoEgresosAsync(
        int empresaId, int? anio, CancellationToken ct = default, string? desde = null, string? hasta = null);
}
