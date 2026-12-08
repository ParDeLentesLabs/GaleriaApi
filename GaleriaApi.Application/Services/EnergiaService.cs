using System.Globalization;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Application.Services;

/// <summary>
/// Cálculo de consumo de energía eléctrica: lecturas de los medidores, sus conversiones mes a mes y
/// la deuda de cada inquilino, como la pantalla del sistema anterior.
/// </summary>
public sealed class EnergiaService : IEnergiaService
{
    private readonly IEnergiaRepository _repo;
    private readonly IGastoMantenimientoRepository _deudas;

    public EnergiaService(IEnergiaRepository repo, IGastoMantenimientoRepository deudas)
    {
        _repo = repo;
        _deudas = deudas;
    }

    public async Task<EnergiaCalculoDto> ObtenerCalculoAsync(int empresaId, int mes, int anno, CancellationToken ct = default)
    {
        ValidarPeriodo(mes, anno);
        var config = await _repo.ObtenerConfiguracionAsync(empresaId, ct);
        var filas = await _repo.ObtenerFilasAsync(empresaId, mes, anno, null, ct);

        return new EnergiaCalculoDto
        {
            Mes       = mes,
            Anno      = anno,
            Periodo   = Arbitrios.NombrePeriodo(mes, anno),
            Factor    = config.Factor,
            Redondear = config.Redondear,
            Filas     = filas.Select(f => MapFila(f, config)).ToList(),
        };
    }

    public async Task<EnergiaConfiguracionDto> GuardarConfiguracionAsync(
        int empresaId, EnergiaConfiguracionDto dto, CancellationToken ct = default)
    {
        Energia.ValidarFactor(dto.Factor);
        await _repo.GuardarConfiguracionAsync(empresaId, dto.Factor, dto.Redondear, ct);
        return new EnergiaConfiguracionDto { Factor = dto.Factor, Redondear = dto.Redondear };
    }

    public async Task<EnergiaFilaDto> GuardarLecturaAsync(
        int empresaId, int padronId, int mes, int anno, GuardarLecturaEnergiaDto dto, CancellationToken ct = default)
    {
        ValidarPeriodo(mes, anno);
        var campo = dto.Campo?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!Energia.Campos.EsValido(campo))
            throw new ArgumentException("Indique qué lectura se guarda: anterior, actual o manual.");

        var valor = LecturaValida(campo, dto.Valor);
        var config = await _repo.ObtenerConfiguracionAsync(empresaId, ct);
        if (!await _repo.GuardarLecturaAsync(empresaId, padronId, campo, valor, config.Factor, config.Redondear, ct))
            throw new KeyNotFoundException("La tienda no está en el padrón activo: no se guardó la lectura.");

        var fila = (await _repo.ObtenerFilasAsync(empresaId, mes, anno, padronId, ct)).FirstOrDefault()
                   ?? throw new KeyNotFoundException("La tienda no está en el padrón activo.");
        return MapFila(fila, config);
    }

    public async Task<int> GuardarLecturasManualesAsync(
        int empresaId, GuardarLecturasManualesDto dto, CancellationToken ct = default)
    {
        if (dto.Lineas is not { Count: > 0 })
            throw new ArgumentException("No hay lecturas para guardar.");

        var vistas = new HashSet<int>();
        var lineas = new List<(int PadronId, decimal? Valor)>();
        foreach (var linea in dto.Lineas)
        {
            if (linea.PadronId <= 0)
                throw new ArgumentException("Hay una lectura que no indica la tienda.");
            if (!vistas.Add(linea.PadronId))
                throw new ArgumentException("La misma tienda aparece dos veces entre las lecturas.");
            lineas.Add((linea.PadronId, LecturaValida(Energia.Campos.Manual, linea.Valor)));
        }

        var encontradas = await _repo.GuardarLecturasManualesAsync(empresaId, lineas, ct);
        if (encontradas == 0)
            throw new KeyNotFoundException("Ninguna de las tiendas está en el padrón activo: no se guardó ninguna lectura.");
        return encontradas;
    }

    public async Task<EnergiaConversionDto> ConvertirActualEnAnteriorAsync(int empresaId, CancellationToken ct = default)
    {
        var r = await _repo.ConvertirActualEnAnteriorAsync(empresaId, ct);
        if (r.Convertidas == 0)
            throw new InvalidOperationException(
                "No hay L. Actual que convertir: en todas las tiendas ya está en cero, así que ya se convirtió.");

        var mensaje = $"{Plural(r.Convertidas, "tienda", "tiendas")}: la L. Actual pasó a L. Anterior y quedó en cero."
                    + (r.YaConvertidas > 0 ? $" {Plural(r.YaConvertidas, "ya estaba en cero y no se tocó", "ya estaban en cero y no se tocaron")}." : "")
                    + " Ahora convierta la lectura manual en L. Actual (paso 3).";
        return MapConversion(r, mensaje);
    }

    public async Task<EnergiaConversionDto> ConvertirManualEnActualAsync(
        int empresaId, ConvertirLecturasDto dto, CancellationToken ct = default)
    {
        ValidarPeriodo(dto.Mes, dto.Anno);
        var config = await _repo.ObtenerConfiguracionAsync(empresaId, ct);
        var r = await _repo.ConvertirManualEnActualAsync(empresaId, dto.Mes, dto.Anno, config.Factor, config.Redondear, ct);
        var periodo = Arbitrios.NombrePeriodo(dto.Mes, dto.Anno);

        if (r.Convertidas == 0)
            throw new InvalidOperationException(r.FaltaConvertirActual > 0
                ? $"No se convirtió ninguna lectura: {Plural(r.FaltaConvertirActual, "tienda con lectura manual todavía tiene", "tiendas con lectura manual todavía tienen")} L. Actual. Primero convierta la L. Actual en L. Anterior (paso 2)."
                : "No hay lecturas manuales que convertir: escríbalas primero en la columna Lect. Manual (paso 1).");

        var mensaje = $"{Plural(r.Convertidas, "lectura manual pasó a L. Actual y quedó", "lecturas manuales pasaron a L. Actual y quedaron")} en el historial de {periodo}."
                    + (r.FaltaConvertirActual > 0
                        ? $" {Plural(r.FaltaConvertirActual, "tienda con L. Actual sin convertir no se tocó", "tiendas con L. Actual sin convertir no se tocaron")} (paso 2)."
                        : "")
                    + (r.SinLecturaManual > 0 ? $" {Plural(r.SinLecturaManual, "tienda no tiene", "tiendas no tienen")} lectura manual." : "");
        return MapConversion(r, mensaje);
    }

    public async Task<EnergiaGeneracionDto> GenerarDeudaAsync(
        int empresaId, GenerarDeudaEnergiaDto dto, CancellationToken ct = default)
    {
        ValidarPeriodo(dto.Mes, dto.Anno);
        var periodo = Arbitrios.NombrePeriodo(dto.Mes, dto.Anno);
        if (!Arbitrios.ConfirmacionValida(dto.Confirmacion, dto.Mes, dto.Anno))
            throw new ArgumentException($"Para generar escriba el período tal cual: {periodo.ToUpperInvariant()}.");
        Energia.ValidarFactor(dto.Factor);
        if (dto.FechaEmision == default || dto.FechaVencimiento == default || dto.LecturaHasta == default)
            throw new ArgumentException("Indique la fecha de emisión, la de vencimiento y hasta qué fecha es la lectura.");

        var excluidas = new HashSet<int>();
        foreach (var padronId in dto.Excluidas ?? [])
        {
            if (padronId <= 0)
                throw new ArgumentException("Hay una tienda desmarcada que no indica cuál es.");
            excluidas.Add(padronId);
        }

        // El factor y el redondeo con que se genera quedan como los vigentes, igual que en pantalla.
        await _repo.GuardarConfiguracionAsync(empresaId, dto.Factor, dto.Redondear, ct);

        var filas = await _repo.ObtenerFilasAsync(empresaId, dto.Mes, dto.Anno, null, ct);
        var porId = filas.ToDictionary(f => f.PadronId);
        var plan = Energia.PlanificarDeuda(
            filas.Select(f => new EnergiaPlanEntrada(f.PadronId, f.LecturaAnterior, f.LecturaActual, f.Libre, f.ReciboMes is not null)),
            dto.Factor, dto.Redondear, excluidas);

        var lineas = plan
            .Where(p => p.Resultado == Energia.Resultados.Generar)
            .Select(p => new GenerarGastoMantenimientoLinea
            {
                Puesto = porId[p.PadronId].Puesto,
                Reg    = porId[p.PadronId].Reg,
                Piso   = porId[p.PadronId].Piso,
                Monto  = p.Consumo,
            })
            .ToList();

        if (lineas.Count == 0)
            throw new InvalidOperationException(
                $"No hay deuda que generar en {periodo}: ninguna tienda marcada tiene consumo sin su deuda del mes.");

        var res = await _deudas.GenerarDeudaAsync(empresaId, new GenerarGastoMantenimientoRequest
        {
            CConcepto             = Energia.CConcepto,
            Concepto              = Energia.Concepto,
            Mes                   = dto.Mes.ToString(CultureInfo.InvariantCulture),
            Anno                  = dto.Anno,
            FechaEmision          = dto.FechaEmision.Date,
            FechaVencimiento      = dto.FechaVencimiento.Date,
            LecturaHasta          = dto.LecturaHasta.Date,
            NumeroInicial         = 0,
            ConceptosEquivalentes = [Energia.CConceptoAnterior],
            Lineas                = lineas,
        }, ct);

        var generadas = res.Detalle.Where(d => d.Estado == "GENERADA").ToList();
        var total = generadas.Sum(d => d.Monto);
        var mensaje = res.Insertadas > 0
            ? $"Se generó la deuda de energía de {periodo}: {Plural(res.Insertadas, "tienda", "tiendas")} por S/ {Soles(total)}"
              + (generadas.Count == 1 ? $" (recibo {generadas[0].Recibo})." : $" (recibos {generadas[0].Recibo} al {generadas[^1].Recibo}).")
            : $"No se generó ninguna deuda de energía de {periodo}.";
        if (res.Omitidas > 0)
            mensaje += $" {Plural(res.Omitidas, "tienda ya tenía", "tiendas ya tenían")} su deuda del mes y se omitieron.";

        return new EnergiaGeneracionDto
        {
            Insertadas = res.Insertadas,
            Omitidas   = res.Omitidas,
            Total      = total,
            Message    = mensaje,
            Detalle    = res.Detalle.Select(d => new GenerarGastoLineaResultadoDto
            {
                Puesto = d.Puesto,
                Monto  = d.Monto,
                Estado = d.Estado,
                Recibo = d.Recibo,
            }).ToList(),
        };
    }

    /// <summary>Anterior y actual son obligatorias; la manual en blanco o en cero queda pendiente de tomar.</summary>
    private static decimal? LecturaValida(string campo, decimal? valor)
    {
        if (campo == Energia.Campos.Manual && valor is null or 0m) return null;
        if (valor is not decimal v)
            throw new ArgumentException($"Escriba la {Energia.Campos.Nombre(campo)}: en blanco solo puede quedar la lectura manual.");
        Energia.ValidarLectura(v, campo);
        return v;
    }

    private static EnergiaFilaDto MapFila(EnergiaFila f, EnergiaConfiguracion config) => new()
    {
        PadronId        = f.PadronId,
        Puesto          = f.Puesto,
        Piso            = f.Piso,
        Socio           = f.Socio,
        Reg             = f.Reg,
        Situacion       = f.Situacion,
        Libre           = f.Libre,
        LecturaAnterior = f.LecturaAnterior,
        LecturaActual   = f.LecturaActual,
        LecturaManual   = f.LecturaManual,
        Diferencia      = Energia.Diferencia(f.LecturaAnterior, f.LecturaActual),
        Consumo         = Energia.CalcularConsumo(f.LecturaAnterior, f.LecturaActual, config.Factor, config.Redondear),
        ReciboMes       = f.ReciboMes,
        MontoMes        = f.MontoMes,
        PagadoMes       = f.PagadoMes,
        CobradaMes      = f.CobradaMes,
        VencidoSinRenovar = f.VencidoSinRenovar,
    };

    private static EnergiaConversionDto MapConversion(EnergiaConversionResultado r, string mensaje) => new()
    {
        Convertidas          = r.Convertidas,
        YaConvertidas        = r.YaConvertidas,
        FaltaConvertirActual = r.FaltaConvertirActual,
        SinLecturaManual     = r.SinLecturaManual,
        Message              = mensaje,
    };

    private static void ValidarPeriodo(int mes, int anno)
    {
        if (mes is < 1 or > 12 || anno is < 2000 or > 2100)
            throw new ArgumentException("El período no es válido: el mes va de 1 a 12 y el año de 2000 a 2100.");
    }

    private static string Plural(int n, string uno, string varios) => $"{n} {(n == 1 ? uno : varios)}";

    private static string Soles(decimal monto) => monto.ToString("#,0.00", CultureInfo.InvariantCulture);
}
