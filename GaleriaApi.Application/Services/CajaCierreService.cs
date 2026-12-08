using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Application.Services;

/// <summary>
/// Cierre de caja (revisión funcional del 07/12/2026). La caja de un día la cierra la administración o, si nadie lo hace,
/// el cierre automático de las 00:00 de Lima; un día pasado cuenta como cerrado aunque el registro de su cierre todavía
/// no exista. Ver <see cref="ReglasCierreCaja"/>.
/// </summary>
public sealed class CajaCierreService : ICajaCierreService
{
    /// <summary>Hasta cuántos días atrás el cierre automático busca días sin cerrar.</summary>
    private const int DiasHaciaAtras = 45;

    private readonly ICajaCierreRepository _repo;
    private readonly IReportesRepository _reportes;

    public CajaCierreService(ICajaCierreRepository repo, IReportesRepository reportes)
    {
        _repo = repo;
        _reportes = reportes;
    }

    public async Task<CajaCierresDto> ListarAsync(int empresaId, DateTime? desde, DateTime? hasta, CancellationToken ct = default)
    {
        var hoy = HoraPeru.Hoy();
        var h = (hasta ?? hoy).Date;
        var d = (desde ?? h.AddDays(-30)).Date;
        if (d > h) (d, h) = (h, d);
        if ((h - d).TotalDays > 400)
            throw new ArgumentException("Pida como mucho 400 días de cierres de caja.");

        var cierres = await _repo.ListarAsync(empresaId, d, h, ct);
        var reaperturas = (await _repo.ListarReaperturasAsync(empresaId, d, h, ct)).Select(Map).ToList();
        var hoyCierre = cierres.FirstOrDefault(c => c.Fecha.Date == hoy) ?? await _repo.ObtenerAsync(empresaId, hoy, ct);

        return new CajaCierresDto
        {
            Hoy = hoy,
            CajaDeHoy = hoyCierre is null ? await AbiertaAsync(empresaId, hoy, ct) : Map(hoyCierre, reaperturas),
            Dias = cierres.Select(c => Map(c, reaperturas)).ToList(),
            Reaperturas = reaperturas,
        };
    }

    public async Task<CajaDiaDto> CerrarHoyAsync(int empresaId, int usuarioId, string usuario, CancellationToken ct = default)
    {
        var hoy = HoraPeru.Hoy();
        var cierre = await CalcularAsync(empresaId, hoy, automatico: false, usuarioId, usuario, ct);
        await _repo.GuardarAsync(cierre, ct);
        var guardado = await _repo.ObtenerAsync(empresaId, hoy, ct) ?? cierre;
        return Map(guardado, []);
    }

    public async Task<string?> VerificarAsync(int empresaId, DateTime dia, bool esAdministrador, string? motivo, string accion, CancellationToken ct = default)
    {
        var hoy = HoraPeru.Hoy();
        var cerradaAMano = dia.Date >= hoy && await _repo.ObtenerAsync(empresaId, dia.Date, ct) is not null;
        if (!ReglasCierreCaja.EstaCerrada(dia, hoy, cerradaAMano))
            return null;

        var limpio = ReglasCierreCaja.NormalizarMotivo(motivo);
        if (ReglasCierreCaja.Impedimento(dia, hoy, cerradaAMano, esAdministrador, limpio, accion) is { } imp)
            throw new CajaCerradaException(imp.Codigo, imp.Mensaje);
        return limpio;
    }

    public Task RegistrarReaperturaAsync(int empresaId, DateTime dia, string accion, string? recibo, string motivo, int usuarioId, string usuario, CancellationToken ct = default)
        => _repo.RegistrarReaperturaAsync(new CajaReapertura
        {
            EmpresaId = empresaId,
            Fecha = dia.Date,
            Accion = accion,
            Recibo = recibo,
            Motivo = motivo,
            UsuarioId = usuarioId,
            Usuario = usuario,
        }, ct);

    public Task<DateTime?> FechaDeReciboAsync(int empresaId, string recibo, CancellationToken ct = default)
        => _repo.FechaDeReciboAsync(empresaId, recibo, ct);

    public async Task<int> CerrarDiasPasadosAsync(CancellationToken ct = default)
    {
        var hoy = HoraPeru.Hoy();
        var cerrados = 0;
        foreach (var empresaId in await _repo.GaleriasActivasAsync(ct))
        {
            foreach (var dia in await _repo.DiasSinCerrarAsync(empresaId, hoy.AddDays(-DiasHaciaAtras), hoy, ct))
            {
                var cierre = await CalcularAsync(empresaId, dia, automatico: true, null, null, ct);
                if (await _repo.GuardarAsync(cierre, ct)) cerrados++;
            }
        }
        return cerrados;
    }

    private async Task<CajaCierre> CalcularAsync(int empresaId, DateTime dia, bool automatico, int? usuarioId, string? usuario, CancellationToken ct)
    {
        // Los mismos números que el reporte «Movimiento de Caja» de ese día (sin saldo anterior y sin anulados).
        var caja = await _reportes.ObtenerCajaAsync(empresaId, dia.Date, dia.Date, null, null, false, true, ct);
        var vivos = caja.Movimientos.Where(m => !m.Anulado).ToList();
        return new CajaCierre
        {
            EmpresaId = empresaId,
            Fecha = dia.Date,
            Automatico = automatico,
            UsuarioId = usuarioId,
            Usuario = usuario,
            IngresoSoles = vivos.Sum(m => m.IngresoSoles),
            SalidaSoles = vivos.Sum(m => m.SalidaSoles),
            IngresoDolares = vivos.Sum(m => m.IngresoDolares),
            SalidaDolares = vivos.Sum(m => m.SalidaDolares),
            Recibos = vivos.Count,
        };
    }

    private async Task<CajaDiaDto> AbiertaAsync(int empresaId, DateTime hoy, CancellationToken ct)
    {
        var c = await CalcularAsync(empresaId, hoy, false, null, null, ct);
        return new CajaDiaDto
        {
            Fecha = hoy,
            Cerrada = false,
            Estado = "ABIERTA",
            IngresoSoles = c.IngresoSoles,
            SalidaSoles = c.SalidaSoles,
            IngresoDolares = c.IngresoDolares,
            SalidaDolares = c.SalidaDolares,
            Recibos = c.Recibos,
        };
    }

    private static CajaDiaDto Map(CajaCierre c, IReadOnlyList<CajaReaperturaDto> reaperturas) => new()
    {
        Fecha = c.Fecha,
        Cerrada = true,
        Estado = c.Automatico ? "AUTOMATICA" : "CERRADA",
        CerradaPor = c.Automatico ? "Cierre automático (00:00)" : c.Usuario,
        CerradaEn = c.FechaRegistro,
        IngresoSoles = c.IngresoSoles,
        SalidaSoles = c.SalidaSoles,
        IngresoDolares = c.IngresoDolares,
        SalidaDolares = c.SalidaDolares,
        Recibos = c.Recibos,
        Reaperturas = reaperturas.Where(r => r.Fecha.Date == c.Fecha.Date).ToList(),
    };

    private static CajaReaperturaDto Map(CajaReapertura r) => new()
    {
        Fecha = r.Fecha,
        Accion = r.Accion,
        Recibo = r.Recibo,
        Motivo = r.Motivo,
        Usuario = r.Usuario,
        FechaRegistro = r.FechaRegistro,
    };
}
