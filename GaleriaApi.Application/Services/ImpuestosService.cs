using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Application.Services;

/// <summary>
/// Impuesto de arrendamiento como el módulo Impuestos de FoxPro: la declaración parte de los
/// contratos vigentes (arren.scx), redondea a soles enteros hacia arriba y guarda, por cada
/// tienda, el pago a SUNAT (cuadro2.scx). El cálculo vive en <see cref="CalculoImpuestoArrendamiento"/>.
/// </summary>
public sealed class ImpuestosService : IImpuestosService
{
    private static readonly string[] _meses =
    [
        "", "Enero","Febrero","Marzo","Abril","Mayo","Junio",
        "Julio","Agosto","Setiembre","Octubre","Noviembre","Diciembre"
    ];

    private readonly IImpuestosRepository _repo;

    public ImpuestosService(IImpuestosRepository repo) => _repo = repo;

    public async Task<ConstanteImpuestoDto> ObtenerConstantesAsync(int empresaId, CancellationToken ct = default)
    {
        var entity = await _repo.ObtenerConstantesAsync(empresaId, ct)
            ?? new ConstanteImpuesto { EmpresaId = empresaId };
        return MapConstante(entity);
    }

    public async Task<ConstanteImpuestoDto> GuardarConstantesAsync(int empresaId, ActualizarConstanteImpuestoDto dto, CancellationToken ct = default)
    {
        // Porcentajes negativos y una UIT de cero o negativa se guardaban y torcían todo el cálculo (B-07 del CODIGO 123).
        if (dto.PorcentajeRenta is < 0 or > 100 || dto.PorcentajeIGV is < 0 or > 100 || dto.TasaRetencion is < 0 or > 100)
            throw new ArgumentException("Los porcentajes deben estar entre 0 y 100.");
        if (dto.UIT <= 0)
            throw new ArgumentException("La UIT debe ser mayor a cero.");

        var entity = new ConstanteImpuesto
        {
            EmpresaId       = empresaId,
            PorcentajeRenta = dto.PorcentajeRenta,
            PorcentajeIGV   = dto.PorcentajeIGV,
            UIT             = dto.UIT,
            TasaRetencion   = dto.TasaRetencion,
            Observacion     = dto.Observacion.Trim(),
            FechaModificacion = DateTime.UtcNow,
        };
        await _repo.GuardarConstantesAsync(entity, ct);
        return MapConstante(entity);
    }

    // ── Periodos ──────────────────────────────────────────────────────────
    public async Task<IReadOnlyList<PeriodoImpuestoDto>> ListarPeriodosAsync(int empresaId, CancellationToken ct = default)
    {
        var items = await _repo.ListarPeriodosAsync(empresaId, ct);
        return items.Select(MapPeriodo).ToList();
    }

    public async Task<PeriodoImpuestoDto> CrearPeriodoAsync(int empresaId, CrearPeriodoDto dto, CancellationToken ct = default)
    {
        if (dto.Mes < 1 || dto.Mes > 12)
            throw new ArgumentException("Mes debe estar entre 1 y 12.");
        if (dto.Anio < 2000 || dto.Anio > 2100)
            throw new ArgumentException("Año inválido.");
        ValidarTipoCambio(dto.TipoCambio);

        var existente = await _repo.ObtenerPeriodoAsync(empresaId, dto.Anio, dto.Mes, ct);
        if (existente is not null)
            throw new InvalidOperationException($"Ya existe un periodo para {_meses[dto.Mes]} {dto.Anio}.");

        var entity = new PeriodoImpuesto
        {
            EmpresaId        = empresaId,
            Anio             = dto.Anio,
            Mes              = dto.Mes,
            Descripcion      = string.IsNullOrWhiteSpace(dto.Descripcion)
                ? $"{_meses[dto.Mes]} {dto.Anio}"
                : dto.Descripcion.Trim(),
            FechaVencimiento = dto.FechaVencimiento?.Date,
            TipoCambio       = dto.TipoCambio,
            FechaCreacion    = DateTime.UtcNow,
        };
        entity.PeriodoId = await _repo.InsertarPeriodoAsync(entity, ct);
        return MapPeriodo(entity);
    }

    public async Task<PeriodoImpuestoDto> ActualizarPeriodoAsync(int periodoId, int empresaId, ActualizarPeriodoDto dto, CancellationToken ct = default)
    {
        ValidarTipoCambio(dto.TipoCambio);
        var periodo = await PeriodoAsync(periodoId, empresaId, ct);
        periodo.FechaVencimiento = dto.FechaVencimiento?.Date;
        periodo.TipoCambio = dto.TipoCambio;
        await _repo.ActualizarPeriodoAsync(periodo, ct);
        return MapPeriodo(await PeriodoAsync(periodoId, empresaId, ct));
    }

    public async Task EliminarPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default)
    {
        await PeriodoAsync(periodoId, empresaId, ct);
        var filas = await _repo.ListarArrendamientoAsync(periodoId, empresaId, ct);
        if (filas.Count > 0)
        {
            throw new InvalidOperationException(
                $"El período ya tiene {filas.Count} fila(s) grabada(s): solo se borra un período vacío. " +
                "Si fue un error, borra sus filas en Datos de SUNAT o déjalo cerrado.");
        }
        if (await _repo.EliminarPeriodoAsync(periodoId, empresaId, ct) == 0)
            throw new InvalidOperationException("No se pudo borrar el período.");
    }

    public async Task<PeriodoImpuestoDto> CerrarPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default)
    {
        var filas = await _repo.CerrarPeriodoAsync(periodoId, empresaId, ct);
        if (filas == 0)
            throw new InvalidOperationException("Periodo no encontrado o ya estaba cerrado.");
        return MapPeriodo(await PeriodoAsync(periodoId, empresaId, ct));
    }

    public async Task<PeriodoImpuestoDto> ReabrirPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default)
    {
        var filas = await _repo.ReabrirPeriodoAsync(periodoId, empresaId, ct);
        if (filas == 0)
            throw new InvalidOperationException("Periodo no encontrado o ya estaba abierto.");
        return MapPeriodo(await PeriodoAsync(periodoId, empresaId, ct));
    }

    // ── Generar impuesto (arren.scx) ──────────────────────────────────────
    public async Task<PropuestaImpuestoDto> ObtenerPropuestaAsync(
        int periodoId, int empresaId, decimal? tipoCambio, CancellationToken ct = default)
    {
        ValidarTipoCambio(tipoCambio);
        var periodo = await PeriodoAsync(periodoId, empresaId, ct);
        var constantes = await ConstantesAsync(empresaId, ct);
        var tcSunat = await _repo.ObtenerTipoCambioSunatAsync(FinDeMes(periodo), ct);
        var tc = tipoCambio ?? periodo.TipoCambio ?? tcSunat ?? 0m;

        var contratos = await _repo.ListarContratosVigentesAsync(empresaId, InicioDeMes(periodo), FinDeMes(periodo), ct);
        var grabadas = await _repo.ListarArrendamientoAsync(periodoId, empresaId, ct);

        var filas = contratos.Select(c =>
        {
            var r = CalculoImpuestoArrendamiento.Calcular(
                c.Moneda, c.PagoMensual, tc, constantes.PorcentajeRenta, constantes.PorcentajeIGV);
            return new PropuestaFilaDto
            {
                Reg        = c.Reg,
                Tienda     = c.Tienda,
                Piso       = c.Piso,
                Nombre     = c.Nombre,
                Documento  = c.Documento,
                Metraje    = c.Metraje,
                Upe        = c.Upe,
                Moneda     = CalculoImpuestoArrendamiento.NormalizarMoneda(c.Moneda),
                Monto      = c.PagoMensual,
                TipoCambio = CalculoImpuestoArrendamiento.EsDolares(c.Moneda) ? tc : 0m,
                BaseSoles  = r.BaseSoles,
                Igv        = r.Igv,
                Neto       = r.Neto,
                Tributo    = r.Tributo,
                Marcada    = true,
                FechaFin   = c.FechaFin,
                VencidoSinRenovar = c.FechaFin is { } fin && fin.Date < InicioDeMes(periodo).Date,
            };
        }).ToList();

        return new PropuestaImpuestoDto
        {
            Periodo         = MapPeriodo(periodo),
            TipoCambio      = tc,
            TipoCambioSunat = tcSunat,
            PorcentajeRenta = constantes.PorcentajeRenta,
            PorcentajeIGV   = constantes.PorcentajeIGV,
            FechaEmision    = periodo.FechaEmision ?? HoraPeru.Hoy(),
            FilasGrabadas   = grabadas.Count,
            FilasPagadas    = grabadas.Count(g => g.TienePago),
            Filas           = filas,
        };
    }

    public async Task<ResumenImpuestoPeriodoDto> GrabarAsync(
        int periodoId, int empresaId, GrabarImpuestoDto dto, CancellationToken ct = default)
    {
        ValidarTipoCambio(dto.TipoCambio);
        var periodo = await PeriodoAsync(periodoId, empresaId, ct);
        var constantes = await ConstantesAsync(empresaId, ct);

        var regs = dto.Regs.Where(r => r > 0).ToHashSet();
        if (regs.Count == 0)
            throw new ArgumentException("Marca al menos un contrato para grabar.");

        // Se vuelve a calcular en el servidor con los contratos del período: lo que se graba no
        // depende de lo que la pantalla tenía en memoria.
        var contratos = await _repo.ListarContratosVigentesAsync(empresaId, InicioDeMes(periodo), FinDeMes(periodo), ct);
        var elegidos = contratos.Select((c, i) => (Contrato: c, Orden: i + 1))
                                .Where(x => regs.Contains(x.Contrato.Reg))
                                .ToList();
        var faltan = regs.Except(elegidos.Select(x => x.Contrato.Reg)).ToList();
        if (faltan.Count > 0)
        {
            throw new InvalidOperationException(
                $"{faltan.Count} contrato(s) marcado(s) ya no están vigentes (Reg {string.Join(", ", faltan.Take(5))}). " +
                "Vuelve a pulsar Generar.");
        }
        if (dto.TipoCambio <= 0 && elegidos.Any(x => CalculoImpuestoArrendamiento.EsDolares(x.Contrato.Moneda)))
            throw new ArgumentException("Falta el tipo de cambio: hay contratos en dólares.");

        var filas = elegidos.Select(x =>
        {
            var c = x.Contrato;
            var dolares = CalculoImpuestoArrendamiento.EsDolares(c.Moneda);
            var r = CalculoImpuestoArrendamiento.Calcular(
                c.Moneda, c.PagoMensual, dto.TipoCambio, constantes.PorcentajeRenta, constantes.PorcentajeIGV);
            return new Arrendamiento
            {
                Reg           = c.Reg,
                Tienda        = c.Tienda,
                Nombre        = c.Nombre,
                Piso          = c.Piso,
                Documento     = c.Documento,
                Metraje       = c.Metraje,
                Upe           = c.Upe,
                Moneda        = CalculoImpuestoArrendamiento.NormalizarMoneda(c.Moneda),
                Monto         = c.PagoMensual,
                TipoCambio    = dolares ? dto.TipoCambio : 0m,
                Porcentaje    = constantes.PorcentajeRenta,
                MontoBruto    = r.BaseSoles,
                IGV           = r.Igv,
                MontoNeto     = r.Neto,
                ImpuestoRenta = r.Tributo,
                Estado        = "CALCULADO",
                Orden         = x.Orden,
            };
        }).ToList();

        await _repo.ReemplazarArrendamientoAsync(
            periodoId, empresaId, filas, dto.TipoCambio, dto.FechaEmision?.Date ?? HoraPeru.Hoy(), ct);
        return await ObtenerResumenPeriodoAsync(periodoId, empresaId, ct);
    }

    public async Task<ResumenImpuestoPeriodoDto> ObtenerResumenPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default)
    {
        var periodo = await PeriodoAsync(periodoId, empresaId, ct);
        var detalle = await _repo.ListarArrendamientoAsync(periodoId, empresaId, ct);
        var dtos = detalle.Select(MapArrendamiento).ToList();

        return new ResumenImpuestoPeriodoDto
        {
            Periodo            = MapPeriodo(periodo),
            Detalle            = dtos,
            TotalMontoBruto    = dtos.Sum(d => d.MontoBruto),
            TotalIGV           = dtos.Sum(d => d.IGV),
            TotalMontoNeto     = dtos.Sum(d => d.MontoNeto),
            TotalImpuestoRenta = dtos.Sum(d => d.ImpuestoRenta),
            TotalInteres       = dtos.Sum(d => d.Interes),
            TotalImportePagado = dtos.Sum(d => d.ImportePagado),
            CantidadTiendas    = dtos.Count,
            CantidadPagadas    = dtos.Count(d => d.TienePago),
        };
    }

    // ── Datos de SUNAT (cuadro2.scx) ──────────────────────────────────────
    public async Task<ResumenImpuestoPeriodoDto> GuardarSunatAsync(
        int periodoId, int empresaId, GuardarSunatDto dto, CancellationToken ct = default)
    {
        await PeriodoAsync(periodoId, empresaId, ct);
        var constantes = await ConstantesAsync(empresaId, ct);

        var filas = new List<Arrendamiento>();
        foreach (var f in dto.Filas)
        {
            var tienda = (f.Tienda ?? string.Empty).Trim().ToUpperInvariant();
            if (tienda.Length == 0)
                throw new ArgumentException("Cada línea necesita la tienda.");
            if (f.Monto < 0 || f.TipoCambio < 0 || f.MontoBruto < 0 || f.ImpuestoRenta < 0 || f.Interes < 0 || f.ImportePagado < 0)
                throw new ArgumentException($"La tienda {tienda} tiene importes negativos.");
            if (f.TipoCambio > 100)
                throw new ArgumentException($"El tipo de cambio de la tienda {tienda} no es válido.");

            // La base y el tributo llegan como los dejó la pantalla, con las reglas de FoxPro
            // (se recalculan al cambiar el monto o el TC y se pueden corregir a mano). El neto y
            // el IGV salen de la base, como en Generar.
            var (neto, igv) = CalculoImpuestoArrendamiento.Neto(f.MontoBruto, constantes.PorcentajeIGV);
            filas.Add(new Arrendamiento
            {
                ArrendamientoId = f.ArrendamientoId,
                Tienda          = tienda,
                Piso            = (f.Piso ?? string.Empty).Trim(),
                Nombre          = (f.Nombre ?? string.Empty).Trim().ToUpperInvariant(),
                Documento       = (f.Documento ?? string.Empty).Trim(),
                Moneda          = CalculoImpuestoArrendamiento.NormalizarMoneda(f.Moneda),
                Monto           = f.Monto,
                TipoCambio      = f.TipoCambio,
                Porcentaje      = constantes.PorcentajeRenta,
                MontoBruto      = f.MontoBruto,
                IGV             = igv,
                MontoNeto       = neto,
                ImpuestoRenta   = f.ImpuestoRenta,
                Interes         = f.Interes,
                ImportePagado   = f.ImportePagado,
                FechaPago       = f.FechaPago?.Date,
                NumeroOrden     = (f.NumeroOrden ?? string.Empty).Trim(),
            });
        }

        var repetidas = filas.GroupBy(f => f.Tienda).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (repetidas.Count > 0)
            throw new ArgumentException($"La tienda {repetidas[0]} está dos veces en el período.");

        if (filas.Count > 0)
            await _repo.GuardarFilasSunatAsync(periodoId, empresaId, filas, ct);
        return await ObtenerResumenPeriodoAsync(periodoId, empresaId, ct);
    }

    public async Task<ResumenImpuestoPeriodoDto> EliminarFilaAsync(
        int periodoId, int arrendamientoId, int empresaId, CancellationToken ct = default)
    {
        await PeriodoAsync(periodoId, empresaId, ct);
        if (await _repo.EliminarFilaAsync(periodoId, arrendamientoId, empresaId, ct) == 0)
            throw new InvalidOperationException("La línea ya no existe en el período.");
        return await ObtenerResumenPeriodoAsync(periodoId, empresaId, ct);
    }

    // ── Reporte anual (rimpuesto.FRX) ─────────────────────────────────────
    public async Task<ReporteAnualImpuestoDto> ReporteAnualAsync(int empresaId, int anio, CancellationToken ct = default)
    {
        if (anio < 2000 || anio > 2100)
            throw new ArgumentException("Año inválido.");

        var filas = (await _repo.ListarArrendamientoAnualAsync(empresaId, anio, ct))
            .Select(x => new ReporteAnualFilaDto
            {
                Tienda        = x.Fila.Tienda,
                Piso          = x.Fila.Piso,
                Nombre        = x.Fila.Nombre,
                Documento     = x.Fila.Documento,
                Mes           = x.Mes,
                Periodo       = $"{x.Mes:00}/{anio}",
                Moneda        = x.Fila.Moneda,
                Monto         = x.Fila.Monto,
                TipoCambio    = x.Fila.TipoCambio,
                MontoBruto    = x.Fila.MontoBruto,
                ImpuestoRenta = x.Fila.ImpuestoRenta,
                Interes       = x.Fila.Interes,
                ImportePagado = x.Fila.ImportePagado,
                FechaPago     = x.Fila.FechaPago,
                NumeroOrden   = x.Fila.NumeroOrden,
            })
            .ToList();

        return new ReporteAnualImpuestoDto
        {
            Anio               = anio,
            Filas              = filas,
            TotalMontoBruto    = filas.Sum(f => f.MontoBruto),
            TotalImpuestoRenta = filas.Sum(f => f.ImpuestoRenta),
            TotalInteres       = filas.Sum(f => f.Interes),
            TotalImportePagado = filas.Sum(f => f.ImportePagado),
        };
    }

    // ── Ayudantes ─────────────────────────────────────────────────────────
    private async Task<PeriodoImpuesto> PeriodoAsync(int periodoId, int empresaId, CancellationToken ct) =>
        await _repo.ObtenerPeriodoPorIdAsync(periodoId, empresaId, ct)
        ?? throw new KeyNotFoundException("Periodo no encontrado.");

    private async Task<ConstanteImpuesto> ConstantesAsync(int empresaId, CancellationToken ct) =>
        await _repo.ObtenerConstantesAsync(empresaId, ct) ?? new ConstanteImpuesto { EmpresaId = empresaId };

    /// <summary>El primer día del mes declarado; con FinDeMes acota el período.</summary>
    private static DateTime InicioDeMes(PeriodoImpuesto p) => new(p.Anio, p.Mes, 1);

    private static DateTime FinDeMes(PeriodoImpuesto p) =>
        new DateTime(p.Anio, p.Mes, 1).AddMonths(1).AddDays(-1);

    /// <summary>
    /// Vacío o cero es «sin tipo de cambio» (vale si no hay contratos en dólares); si se escribe, entre los mismos topes que
    /// el del día: 0,001 pasaba y convertía los dólares en casi nada (B-07 del CODIGO 123).
    /// </summary>
    private static void ValidarTipoCambio(decimal? tipoCambio)
    {
        if (tipoCambio is < 0 || tipoCambio is > 0 and (< ReglasTipoCambioDia.Minimo or > ReglasTipoCambioDia.Maximo))
            throw new ArgumentException(
                $"El tipo de cambio debe estar entre {ReglasTipoCambioDia.Minimo:0.##} y {ReglasTipoCambioDia.Maximo:0.##} soles por dólar " +
                "(o vacío si no hay contratos en dólares).");
    }

    private static ConstanteImpuestoDto MapConstante(ConstanteImpuesto e) => new()
    {
        ConstanteImpuestoId = e.ConstanteImpuestoId,
        PorcentajeRenta     = e.PorcentajeRenta,
        PorcentajeIGV       = e.PorcentajeIGV,
        UIT                 = e.UIT,
        TasaRetencion       = e.TasaRetencion,
        Observacion         = e.Observacion,
        FechaModificacion   = e.FechaModificacion,
    };

    private static PeriodoImpuestoDto MapPeriodo(PeriodoImpuesto e) => new()
    {
        PeriodoId        = e.PeriodoId,
        Anio             = e.Anio,
        Mes              = e.Mes,
        Descripcion      = e.Descripcion,
        Estado           = e.Estado,
        FechaCreacion    = e.FechaCreacion,
        FechaCierre      = e.FechaCierre,
        NombreMes        = e.Mes >= 1 && e.Mes <= 12 ? _meses[e.Mes] : string.Empty,
        Periodo          = $"{e.Mes:00}/{e.Anio}",
        FechaVencimiento = e.FechaVencimiento,
        TipoCambio       = e.TipoCambio,
        FechaEmision     = e.FechaEmision,
        Filas            = e.Filas,
        Pagadas          = e.Pagadas,
        TotalTributo     = e.TotalTributo,
    };

    private static ArrendamientoDto MapArrendamiento(Arrendamiento a) => new()
    {
        ArrendamientoId = a.ArrendamientoId,
        Reg             = a.Reg,
        Tienda          = a.Tienda,
        Nombre          = a.Nombre,
        Piso            = a.Piso,
        Documento       = a.Documento,
        Metraje         = a.Metraje,
        Upe             = a.Upe,
        Moneda          = a.Moneda,
        Monto           = a.Monto,
        TipoCambio      = a.TipoCambio,
        Porcentaje      = a.Porcentaje,
        MontoBruto      = a.MontoBruto,
        IGV             = a.IGV,
        MontoNeto       = a.MontoNeto,
        ImpuestoRenta   = a.ImpuestoRenta,
        NumeroOrden     = a.NumeroOrden,
        FechaPago       = a.FechaPago,
        Interes         = a.Interes,
        ImportePagado   = a.ImportePagado,
        TienePago       = a.TienePago,
        Estado          = a.Estado,
        FechaCalculo    = a.FechaCalculo,
    };
}
