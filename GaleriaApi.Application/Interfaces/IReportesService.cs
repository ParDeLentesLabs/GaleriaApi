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

    Task<IReadOnlyList<FechaVencimientoDto>> ObtenerFechasVencimientoAsync(
        int empresaId, int? diasAnticipacion, bool soloProximos, CancellationToken ct = default);

    Task<IReadOnlyList<DetalleGastoDto>> ObtenerDetalleGastosAsync(
        int empresaId, string? fechaDesde, string? fechaHasta, CancellationToken ct = default);

    Task<IReadOnlyList<DeudaMantenimientoDto>> ObtenerDeudasMantenimientoAsync(
        int empresaId, string? piso, bool incluirPorVencer, CancellationToken ct = default);

    Task<IReadOnlyList<MovimientoCajaDto>> ObtenerEgresoCajaAsync(
        int empresaId, string? fechaDesde, string? fechaHasta, string? concepto, CancellationToken ct = default);

    Task<IReadOnlyList<AcumuladoMesDto>> ObtenerAcumuladoIngresosAsync(
        int empresaId, int? anio, CancellationToken ct = default);

    Task<IReadOnlyList<AcumuladoMesDto>> ObtenerAcumuladoEgresosAsync(
        int empresaId, int? anio, CancellationToken ct = default);
}
