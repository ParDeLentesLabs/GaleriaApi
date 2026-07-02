using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;

namespace GaleriaApi.Application.Services;

public sealed class ReportesService : IReportesService
{
    private readonly IReportesRepository _repo;

    public ReportesService(IReportesRepository repo) => _repo = repo;

    public async Task<IReadOnlyList<MovimientoCajaDto>> ObtenerMovimientoCajaAsync(
        int empresaId, string? fechaDesde, string? fechaHasta, string? grupo, CancellationToken ct = default)
    {
        DateTime? desde = ParseFecha(fechaDesde);
        DateTime? hasta = ParseFecha(fechaHasta);
        return await _repo.ObtenerMovimientoCajaAsync(empresaId, desde, hasta, grupo?.Trim(), ct);
    }

    public async Task<IReadOnlyList<ReciboAnuladoDto>> ObtenerRecibosAnuladosAsync(
        int empresaId, string? fechaDesde, string? fechaHasta, CancellationToken ct = default)
    {
        DateTime? desde = ParseFecha(fechaDesde);
        DateTime? hasta = ParseFecha(fechaHasta);
        return await _repo.ObtenerRecibosAnuladosAsync(empresaId, desde, hasta, ct);
    }

    public async Task<IReadOnlyList<FechaVencimientoDto>> ObtenerFechasVencimientoAsync(
        int empresaId, int? diasAnticipacion, bool soloProximos, CancellationToken ct = default)
        => await _repo.ObtenerFechasVencimientoAsync(empresaId, diasAnticipacion, soloProximos, ct);

    public async Task<IReadOnlyList<DetalleGastoDto>> ObtenerDetalleGastosAsync(
        int empresaId, string? fechaDesde, string? fechaHasta, CancellationToken ct = default)
    {
        DateTime? desde = ParseFecha(fechaDesde);
        DateTime? hasta = ParseFecha(fechaHasta);
        return await _repo.ObtenerDetalleGastosAsync(empresaId, desde, hasta, ct);
    }

    public async Task<IReadOnlyList<DeudaMantenimientoDto>> ObtenerDeudasMantenimientoAsync(
        int empresaId, string? piso, CancellationToken ct = default)
        => await _repo.ObtenerDeudasMantenimientoAsync(empresaId, piso?.Trim(), ct);

    public async Task<IReadOnlyList<MovimientoCajaDto>> ObtenerEgresoCajaAsync(
        int empresaId, string? fechaDesde, string? fechaHasta, string? concepto, CancellationToken ct = default)
    {
        DateTime? desde = ParseFecha(fechaDesde);
        DateTime? hasta = ParseFecha(fechaHasta);
        return await _repo.ObtenerEgresoCajaAsync(empresaId, desde, hasta, concepto?.Trim(), ct);
    }

    public async Task<IReadOnlyList<AcumuladoMesDto>> ObtenerAcumuladoIngresosAsync(
        int empresaId, int? anio, CancellationToken ct = default)
        => await _repo.ObtenerAcumuladoIngresosAsync(empresaId, anio ?? DateTime.Today.Year, ct);

    public async Task<IReadOnlyList<AcumuladoMesDto>> ObtenerAcumuladoEgresosAsync(
        int empresaId, int? anio, CancellationToken ct = default)
        => await _repo.ObtenerAcumuladoEgresosAsync(empresaId, anio ?? DateTime.Today.Year, ct);

    private static DateTime? ParseFecha(string? valor)
        => !string.IsNullOrWhiteSpace(valor) && DateTime.TryParse(valor, out var d) ? d : null;
}
