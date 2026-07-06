using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IReportesRepository
{
    Task<IReadOnlyList<MovimientoCajaDto>> ObtenerMovimientoCajaAsync(
        int empresaId, DateTime? fechaDesde, DateTime? fechaHasta, string? grupo, CancellationToken ct = default);

    Task<IReadOnlyList<ReciboAnuladoDto>> ObtenerRecibosAnuladosAsync(
        int empresaId, DateTime? fechaDesde, DateTime? fechaHasta, CancellationToken ct = default);

    Task<IReadOnlyList<FechaVencimientoDto>> ObtenerFechasVencimientoAsync(
        int empresaId, int? diasAnticipacion, bool soloProximos, CancellationToken ct = default);

    Task<IReadOnlyList<DetalleGastoDto>> ObtenerDetalleGastosAsync(
        int empresaId, DateTime? fechaDesde, DateTime? fechaHasta, CancellationToken ct = default);

    Task<IReadOnlyList<DeudaMantenimientoDto>> ObtenerDeudasMantenimientoAsync(
        int empresaId, string? piso, CancellationToken ct = default);

    Task<IReadOnlyList<MovimientoCajaDto>> ObtenerEgresoCajaAsync(
        int empresaId, DateTime? fechaDesde, DateTime? fechaHasta, string? concepto, CancellationToken ct = default);

    Task<IReadOnlyList<AcumuladoMesDto>> ObtenerAcumuladoIngresosAsync(
        int empresaId, int anio, CancellationToken ct = default);

    Task<IReadOnlyList<AcumuladoMesDto>> ObtenerAcumuladoEgresosAsync(
        int empresaId, int anio, CancellationToken ct = default);
}
