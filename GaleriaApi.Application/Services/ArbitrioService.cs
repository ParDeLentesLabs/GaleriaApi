using System.Globalization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Application.Services;

public sealed class ArbitrioService : IArbitrioService
{
    private const int MaximoHistorial = 200;

    private readonly IArbitrioRepository _repo;

    public ArbitrioService(IArbitrioRepository repo)
    {
        _repo = repo;
    }

    public async Task<IReadOnlyList<ArbitrioFactorDto>> ListarFactoresAsync(int empresaId, CancellationToken ct = default)
    {
        var factores = await _repo.ListarFactoresAsync(empresaId, MaximoHistorial, ct);
        return factores.Select(MapFactor).ToList();
    }

    public async Task<ArbitrioFactorDto> CambiarFactorAsync(
        int empresaId, string usuario, CambiarFactorArbitrioDto dto, CancellationToken ct = default)
    {
        Arbitrios.ValidarFactor(dto.Valor);

        // Registrar otra vez el mismo valor solo agrega ruido al histórico.
        var vigente = await _repo.ObtenerFactorVigenteAsync(empresaId, ct);
        if (vigente is not null && vigente.Valor == dto.Valor)
            throw new ArgumentException($"S/ {dto.Valor:0.####} por m² ya es el factor vigente.");

        var observacion = string.IsNullOrWhiteSpace(dto.Observacion) ? null : dto.Observacion.Trim();
        var nuevo = await _repo.RegistrarFactorAsync(empresaId, dto.Valor, usuario, observacion, ct);
        return MapFactor(nuevo);
    }

    public async Task<ArbitrioCalculoDto> ObtenerCalculoAsync(int empresaId, int mes, int anno, CancellationToken ct = default)
    {
        ValidarPeriodo(mes, anno);

        var factor = await _repo.ObtenerFactorVigenteAsync(empresaId, ct);
        var tiendas = await _repo.ObtenerTiendasAsync(empresaId, mes, anno, ct);
        var valor = factor?.Valor ?? 0m;

        var filas = tiendas.Select(t => new ArbitrioTiendaDto
        {
            TiendaId         = t.TiendaId,
            Codigo           = t.Codigo,
            Piso             = t.Piso,
            Metraje          = t.Metraje,
            Reg              = t.Reg,
            TieneContrato    = t.TieneContrato,
            Cliente          = t.Cliente,
            MontoCalculado   = Arbitrios.CalcularMonto(t.Metraje, valor),
            YaGenerada       = t.YaGenerada,
            MontoGenerado    = t.MontoGenerado,
            ReciboGenerado   = t.ReciboGenerado,
            PagadoMes        = t.PagadoMes,
            CobradaMes       = t.CobradaMes,
            MontoMesAnterior = t.MontoMesAnterior,
            ExcluidaEnPeriodo   = t.ExcluidaEnPeriodo,
            ExcluidaMesAnterior = t.ExcluidaMesAnterior,
        }).ToList();

        return new ArbitrioCalculoDto
        {
            Mes              = mes,
            Anno             = anno,
            Factor           = factor is null ? null : MapFactor(factor),
            TotalTiendas     = filas.Count,
            ConContrato      = filas.Count(f => f.TieneContrato),
            SinContrato      = filas.Count(f => !f.TieneContrato),
            TotalMetros      = filas.Sum(f => f.Metraje),
            TotalCalculado   = filas.Sum(f => f.MontoCalculado),
            TotalConContrato = filas.Where(f => f.TieneContrato).Sum(f => f.MontoCalculado),
            TotalSinContrato = filas.Where(f => !f.TieneContrato).Sum(f => f.MontoCalculado),
            Tiendas          = filas,
        };
    }

    public async Task<ArbitrioGeneracionDto> GenerarAsync(
        int empresaId, string usuario, GenerarArbitriosPeriodoDto dto, CancellationToken ct = default)
    {
        ValidarPeriodo(dto.Mes, dto.Anno);
        if (!Arbitrios.ConfirmacionValida(dto.Confirmacion, dto.Mes, dto.Anno))
            throw new ArgumentException(
                $"Para guardar escriba el período tal cual: {Arbitrios.NombrePeriodo(dto.Mes, dto.Anno).ToUpperInvariant()}.");
        if (dto.FechaEmision == default)
            throw new ArgumentException("Falta la fecha de emisión.");
        if (dto.FechaVencimiento == default)
            throw new ArgumentException("Falta la fecha de vencimiento.");

        var ajustes = new Dictionary<int, decimal>();
        foreach (var ajuste in dto.Ajustes ?? [])
        {
            if (ajuste.TiendaId <= 0)
                throw new ArgumentException("Hay un importe que no indica la tienda.");
            Arbitrios.ValidarAjuste(ajuste.Monto);
            if (!ajustes.TryAdd(ajuste.TiendaId, ajuste.Monto))
                throw new ArgumentException("La misma tienda aparece dos veces entre los importes.");
        }

        var excluidas = new HashSet<int>();
        foreach (var tiendaId in dto.Excluidas ?? [])
        {
            if (tiendaId <= 0)
                throw new ArgumentException("Hay una tienda desmarcada que no indica cuál es.");
            if (!excluidas.Add(tiendaId))
                throw new ArgumentException("La misma tienda aparece dos veces entre las desmarcadas.");
        }

        var resultado = await _repo.GenerarAsync(empresaId, new GenerarArbitriosRequest
        {
            Mes              = dto.Mes,
            Anno             = dto.Anno,
            FechaEmision     = dto.FechaEmision.Date,
            FechaVencimiento = dto.FechaVencimiento.Date,
            Usuario          = usuario,
            Ajustes          = ajustes,
            Excluidas        = excluidas,
        }, ct);

        return MapGeneracion(resultado.Cabecera, Mensaje(resultado.Cabecera));
    }

    public async Task<IReadOnlyList<ArbitrioGeneracionDto>> ListarGeneracionesAsync(
        int empresaId, int? anno, CancellationToken ct = default)
    {
        var generaciones = await _repo.ListarGeneracionesAsync(empresaId, anno, MaximoHistorial, ct);
        return generaciones.Select(g => MapGeneracion(g, null)).ToList();
    }

    public async Task<ArbitrioGeneracionConDetalleDto?> ObtenerGeneracionAsync(
        int empresaId, int generacionId, CancellationToken ct = default)
    {
        var generacion = await _repo.ObtenerGeneracionAsync(empresaId, generacionId, ct);
        if (generacion is null) return null;

        return new ArbitrioGeneracionConDetalleDto
        {
            Cabecera = MapGeneracion(generacion.Cabecera, null),
            Detalle  = generacion.Detalle.Select(d => new ArbitrioGeneracionDetalleDto
            {
                TiendaId       = d.TiendaId,
                Codigo         = d.Codigo,
                Piso           = d.Piso,
                Reg            = d.Reg,
                Cliente        = d.Cliente,
                Metraje        = d.Metraje,
                Factor         = d.Factor,
                MontoCalculado = d.MontoCalculado,
                MontoFinal     = d.MontoFinal,
                Resultado      = d.Resultado,
                Recibo         = d.Recibo,
            }).ToList(),
        };
    }

    private static void ValidarPeriodo(int mes, int anno)
    {
        if (mes < 1 || mes > 12)
            throw new ArgumentException("El mes debe estar entre 1 y 12.");
        if (anno < 2000 || anno > 2100)
            throw new ArgumentException("El año debe estar entre 2000 y 2100.");
    }

    private static string NombrePeriodo(int mes, int anno) => Arbitrios.NombrePeriodo(mes, anno);

    private static string Mensaje(ArbitrioGeneracion g)
    {
        var partes = new List<string>
        {
            g.Generadas > 0
                ? $"Se {Segun(g.Generadas, "generó", "generaron")} {g.Generadas} cargo{Plural(g.Generadas)} de arbitrios " +
                  $"de {NombrePeriodo(g.Mes, g.Anno)} por S/ {Soles(g.TotalGenerado)}."
                : $"Se guardaron los arbitrios de {NombrePeriodo(g.Mes, g.Anno)} sin cargos nuevos."
        };
        if (g.SinContrato > 0)
            partes.Add($"{g.SinContrato} tienda{Plural(g.SinContrato)} sin contrato " +
                       $"{Segun(g.SinContrato, "quedó calculada", "quedaron calculadas")} en el histórico " +
                       $"(S/ {Soles(g.TotalSinContrato)} a cargo de la galería), sin deuda.");
        if (g.YaGeneradas > 0)
            partes.Add($"{g.YaGeneradas} ya {Segun(g.YaGeneradas, "tenía", "tenían")} el cargo del período " +
                       $"y no se {Segun(g.YaGeneradas, "duplicó", "duplicaron")}.");
        if (g.Excluidas > 0)
            partes.Add($"{g.Excluidas} {Segun(g.Excluidas, "quedó desmarcada", "quedaron desmarcadas")} " +
                       $"y no se {Segun(g.Excluidas, "cobró", "cobraron")}.");
        if (g.SinMonto > 0)
            partes.Add($"{g.SinMonto} con importe cero no se {Segun(g.SinMonto, "cobró", "cobraron")}.");
        return string.Join(" ", partes);
    }

    private static string Plural(int n) => n == 1 ? string.Empty : "s";

    private static string Segun(int n, string uno, string varios) => n == 1 ? uno : varios;

    // Con separador de miles y punto decimal, como el resto de importes que ve el usuario,
    // sin depender de la cultura del contenedor.
    private static string Soles(decimal valor) => valor.ToString("#,0.00", CultureInfo.InvariantCulture);

    private static ArbitrioFactorDto MapFactor(ArbitrioFactor f) => new()
    {
        Id           = f.ArbitrioFactorId,
        Valor        = f.Valor,
        VigenteDesde = f.VigenteDesde,
        Usuario      = f.Usuario,
        Observacion  = f.Observacion,
    };

    private static ArbitrioGeneracionDto MapGeneracion(ArbitrioGeneracion g, string? mensaje) => new()
    {
        Id               = g.ArbitrioGeneracionId,
        Mes              = g.Mes,
        Anno             = g.Anno,
        Periodo          = NombrePeriodo(g.Mes, g.Anno),
        Factor           = g.Factor,
        FechaEmision     = g.FechaEmision,
        FechaVencimiento = g.FechaVencimiento,
        TotalTiendas     = g.TotalTiendas,
        TotalMetros      = g.TotalMetros,
        TotalCalculado   = g.TotalCalculado,
        TotalGenerado    = g.TotalGenerado,
        TotalSinContrato = g.TotalSinContrato,
        Generadas        = g.Generadas,
        YaGeneradas      = g.YaGeneradas,
        SinContrato      = g.SinContrato,
        SinMonto         = g.SinMonto,
        Excluidas        = g.Excluidas,
        Usuario          = g.Usuario,
        FechaRegistro    = g.FechaRegistro,
        Message          = mensaje,
    };
}
