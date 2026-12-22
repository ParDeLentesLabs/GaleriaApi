using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Services;
using System.Globalization;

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

    /// <summary>Lo más que se puede pedir de una vez: un año y un mes.</summary>
    public const int DiasMaximosCobrosAnulaciones = 400;

    public async Task<CobrosAnulacionesDto> ObtenerCobrosAnulacionesAsync(
        int empresaId, string? fechaDesde, string? fechaHasta, string? grupo, string? usuario, string? tienda, CancellationToken ct = default)
    {
        var hoy = HoraPeru.Hoy();
        var hasta = ParseFecha(fechaHasta) ?? hoy;
        var desde = ParseFecha(fechaDesde) ?? new DateTime(hasta.Year, hasta.Month, 1);

        if (desde.Date > hasta.Date)
            throw new ArgumentException("La fecha inicial no puede ser posterior a la final.");
        if ((hasta.Date - desde.Date).TotalDays > DiasMaximosCobrosAnulaciones)
            throw new ArgumentException($"Pida un período de hasta {DiasMaximosCobrosAnulaciones} días: con más, el reporte tarda y no se lee.");

        var grupoNormal = string.IsNullOrWhiteSpace(grupo) ? null : grupo.Trim().ToUpperInvariant();
        if (grupoNormal is not null && grupoNormal != "ALQUILER" && grupoNormal != "MANTENIMIENTO")
            throw new ArgumentException("El concepto debe ser ALQUILER, MANTENIMIENTO o ambos.");

        var datos = await _repo.ObtenerCruceCobrosAnulacionesAsync(
            empresaId, desde, hasta, grupoNormal,
            string.IsNullOrWhiteSpace(usuario) ? null : usuario.Trim(),
            string.IsNullOrWhiteSpace(tienda) ? null : tienda.Trim(), ct);

        return CobrosAnulacionesCalculo.Armar(datos, desde, hasta);
    }

    public async Task<IReadOnlyList<AcumuladoConceptoDto>> ObtenerAcumuladoEgresosConceptoAsync(
        int empresaId, int anio, string? grupo, CancellationToken ct = default, string? desde = null, string? hasta = null)
    {
        var (d, h) = RangoLibre(desde, hasta);
        return await _repo.ObtenerAcumuladoEgresosConceptoAsync(empresaId, anio, grupo, ct, d, h);
    }

    /// <summary>
    /// P-10 (AI-1, AE-2): rango libre de los acumulados. Las dos fechas o ninguna (entonces manda el año); hasta 5 años.
    /// </summary>
    private static (DateTime? Desde, DateTime? Hasta) RangoLibre(string? desde, string? hasta)
    {
        var d = ParseFecha(desde);
        var h = ParseFecha(hasta);
        if (d is null && h is null) return (null, null);
        if (d is null || h is null) throw new ArgumentException("Indique las dos fechas del rango, o ninguna para ver el año.");
        if (d > h) throw new ArgumentException("La fecha inicial es posterior a la final.");
        if ((h.Value - d.Value).TotalDays > 366 * 5) throw new ArgumentException("El rango puede abarcar hasta 5 años.");
        return (d, h);
    }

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
        int empresaId, int? anio, CancellationToken ct = default, string? desde = null, string? hasta = null)
    {
        var (d, h) = RangoLibre(desde, hasta);
        return await _repo.ObtenerAcumuladoIngresosAsync(empresaId, anio ?? HoraPeru.Hoy().Year, ct, d, h);
    }

    public async Task<DeudaCobranzaAnualDto> ObtenerDeudaCobranzaAnualAsync(
        int empresaId, int? anio, string? tienda, int? reg, string? grupo, CancellationToken ct = default)
    {
        var año = anio ?? HoraPeru.Hoy().Year;
        if (año is < 2000 or > 2100) throw new ArgumentException("Indique un año válido.");
        var g = grupo?.Trim().ToUpperInvariant();
        g = g is "ALQUILER" or "MANTENIMIENTO" ? g : null;
        return await _repo.ObtenerDeudaCobranzaAnualAsync(
            empresaId, año, string.IsNullOrWhiteSpace(tienda) ? null : tienda.Trim(), reg is > 0 ? reg : null, g, ct);
    }

    public async Task<IReadOnlyList<AcumuladoMesDto>> ObtenerAcumuladoEgresosAsync(
        int empresaId, int? anio, CancellationToken ct = default, string? desde = null, string? hasta = null)
    {
        var (d, h) = RangoLibre(desde, hasta);
        return await _repo.ObtenerAcumuladoEgresosAsync(empresaId, anio ?? HoraPeru.Hoy().Year, ct, d, h);
    }

    private static readonly string[] FormatosFecha = ["yyyy-MM-dd", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.fff", "dd/MM/yyyy"];

    /// <summary>
    /// La fecha de un reporte en aaaa-mm-dd (como la mandan las pantallas) o dd/mm/aaaa. Con TryParse una fecha mal escrita
    /// se ignoraba en silencio y el reporte salía con todo el historial, y «03/10/2026» podía leerse como 10 de marzo (B-21).
    /// </summary>
    private static DateTime? ParseFecha(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        if (!DateTime.TryParseExact(valor.Trim(), FormatosFecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha))
        {
            throw new ArgumentException($"La fecha «{valor.Trim()}» no es válida: use aaaa-mm-dd.");
        }

        ReglasDeDatos.Exigir(ReglasDeDatos.MotivoFecha(fecha, "la fecha del reporte"));
        return fecha;
    }
}
