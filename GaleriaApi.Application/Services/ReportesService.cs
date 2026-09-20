using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Services;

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

    public async Task<CajaReporteDto> ObtenerCajaAsync(
        int empresaId, string? fechaDesde, string? fechaHasta, string? grupo, string? concepto,
        bool incluirAnulados, bool saldoAnteriorEnCero, CancellationToken ct = default)
    {
        DateTime? desde = ParseFecha(fechaDesde);
        DateTime? hasta = ParseFecha(fechaHasta);
        var grupoNormal = string.IsNullOrWhiteSpace(grupo) ? null : grupo.Trim().ToUpperInvariant();
        if (grupoNormal is not null && grupoNormal != "ALQUILER" && grupoNormal != "MANTENIMIENTO")
            throw new ArgumentException("La caja debe ser ALQUILER, MANTENIMIENTO o ambas.");

        return await _repo.ObtenerCajaAsync(
            empresaId, desde, hasta, grupoNormal,
            string.IsNullOrWhiteSpace(concepto) ? null : concepto.Trim(),
            incluirAnulados, saldoAnteriorEnCero, ct);
    }

    public async Task<IReadOnlyList<ReciboAnuladoDto>> ObtenerRecibosAnuladosAsync(
        int empresaId, string? fechaDesde, string? fechaHasta, CancellationToken ct = default)
    {
        DateTime? desde = ParseFecha(fechaDesde);
        DateTime? hasta = ParseFecha(fechaHasta);
        return await _repo.ObtenerRecibosAnuladosAsync(empresaId, desde, hasta, ct);
    }

    public async Task<IReadOnlyList<AcumuladoConceptoDto>> ObtenerAcumuladoEgresosConceptoAsync(
        int empresaId, int anio, string? grupo, CancellationToken ct = default)
        => await _repo.ObtenerAcumuladoEgresosConceptoAsync(empresaId, anio, grupo, ct);

    public async Task<IReadOnlyList<VencimientoAlquilerDto>> ObtenerVencimientosAlquilerAsync(
        int empresaId, int dias, bool incluirPagados, CancellationToken ct = default)
        => await _repo.ObtenerVencimientosAlquilerAsync(empresaId, Math.Clamp(dias, 1, 365), incluirPagados, ct);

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
        int empresaId, string? piso, bool incluirPorVencer, CancellationToken ct = default)
        => await _repo.ObtenerDeudasMantenimientoAsync(empresaId, piso?.Trim(), incluirPorVencer, ct);

    public async Task<IReadOnlyList<MovimientoCajaDto>> ObtenerEgresoCajaAsync(
        int empresaId, string? fechaDesde, string? fechaHasta, string? concepto, CancellationToken ct = default)
    {
        DateTime? desde = ParseFecha(fechaDesde);
        DateTime? hasta = ParseFecha(fechaHasta);
        return await _repo.ObtenerEgresoCajaAsync(empresaId, desde, hasta, concepto?.Trim(), ct);
    }

    public async Task<IReadOnlyList<AcumuladoMesDto>> ObtenerAcumuladoIngresosAsync(
        int empresaId, int? anio, CancellationToken ct = default)
        => await _repo.ObtenerAcumuladoIngresosAsync(empresaId, anio ?? HoraPeru.Hoy().Year, ct);

    public async Task<IReadOnlyList<AcumuladoMesDto>> ObtenerAcumuladoEgresosAsync(
        int empresaId, int? anio, CancellationToken ct = default)
        => await _repo.ObtenerAcumuladoEgresosAsync(empresaId, anio ?? HoraPeru.Hoy().Year, ct);

    private static DateTime? ParseFecha(string? valor)
        => !string.IsNullOrWhiteSpace(valor) && DateTime.TryParse(valor, out var d) ? d : null;
}
