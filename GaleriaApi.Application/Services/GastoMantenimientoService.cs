using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Application.Services;

public sealed class GastoMantenimientoService : IGastoMantenimientoService
{
    private readonly IGastoMantenimientoRepository _repo;

    public GastoMantenimientoService(IGastoMantenimientoRepository repo)
    {
        _repo = repo;
    }

    public async Task<IReadOnlyList<GastoMantenimientoItemDto>> ObtenerPadronAsync(
        int empresaId, int? mes = null, int? anno = null, string? cconcepto = null, CancellationToken ct = default)
    {
        var items = await _repo.ObtenerPadronAsync(empresaId, mes, anno, cconcepto, ct);
        return items.Select(i => new GastoMantenimientoItemDto
        {
            Puesto       = i.Puesto,
            PisoNombre   = i.PisoNombre,
            Nombre       = i.Nombre,
            Local        = i.Local,
            TieneCliente = i.TieneCliente,
            SinCliente   = i.SinCliente,
            Metraje      = i.Metraje,
            Varios       = i.Varios,
            Situacion    = i.Situacion,
            Reg          = i.Reg,
            TieneLibre   = !string.IsNullOrWhiteSpace(i.Libre)
                        || string.Equals(i.Local?.Trim(), "LIBRE", StringComparison.OrdinalIgnoreCase),
            MontoMes     = i.MontoMes,
            YaGenerada   = i.YaGenerada,
            ReciboMes    = i.ReciboMes,
            PagadoMes    = i.PagadoMes,
            CobradaMes   = i.CobradaMes,
        }).ToList();
    }

    public async Task<IReadOnlyList<ConceptoMantenimientoDto>> ObtenerConceptosAsync(
        int empresaId, CancellationToken ct = default)
    {
        var items = await _repo.ObtenerConceptosAsync(empresaId, ct);
        return items.Select(i => new ConceptoMantenimientoDto
        {
            CConcepto = i.CConcepto,
            Concepto  = i.Concepto,
        }).ToList();
    }

    public Task<int> ObtenerProximoReciboAsync(int empresaId, CancellationToken ct = default)
        => _repo.ObtenerProximoReciboAsync(empresaId, ct);

    public Task<IReadOnlyDictionary<string, decimal>> ObtenerMontosMesAnteriorAsync(
        int empresaId, int mes, int anno, string cconcepto, CancellationToken ct = default)
        => _repo.ObtenerMontosMesAnteriorAsync(empresaId, mes, anno, cconcepto, ct);

    public async Task<GenerarGastoResultadoDto> GenerarDeudaAsync(
        int empresaId, GenerarGastoMantenimientoDto dto, CancellationToken ct = default)
    {
        if (dto.Lineas.Count == 0)
            throw new ArgumentException("Debe incluir al menos una línea marcada.");

        // Sin concepto la consulta de lo ya generado quedaba con «IN ()» y respondía 500 (B-04 del CODIGO 123).
        if (string.IsNullOrWhiteSpace(dto.CConcepto))
            throw new ArgumentException("Elija el concepto que se genera.");

        ReglasDeDatos.Exigir(
            ReglasDeDatos.MotivoMes(dto.Mes),
            ReglasDeDatos.MotivoAnno(dto.Anno),
            ReglasDeDatos.MotivoFecha(dto.FechaEmision, "la fecha de emisión"),
            ReglasDeDatos.MotivoFecha(dto.FechaVencimiento, "la fecha de vencimiento"),
            ReglasDeDatos.MotivoFecha(dto.LecturaHasta, "la fecha de lectura"),
            dto.NumeroInicial < 0 ? "El número inicial no puede ser negativo." : null);

        // Un cargo en cero no es deuda: no se puede cobrar y ensucia el estado de cuenta.
        var sinImporte = dto.Lineas.Where(l => l.Monto <= 0).Select(l => l.Puesto).ToList();
        if (sinImporte.Count > 0)
            throw new ArgumentException(
                $"Hay {sinImporte.Count} tienda(s) sin importe: {string.Join(", ", sinImporte.Take(8))}" +
                (sinImporte.Count > 8 ? "…" : "") + ". El monto debe ser mayor a cero.");

        var request = new GenerarGastoMantenimientoRequest
        {
            CConcepto         = dto.CConcepto,
            Concepto          = dto.Concepto,
            Mes               = dto.Mes.ToString(),
            Anno              = dto.Anno,
            FechaEmision      = dto.FechaEmision,
            FechaVencimiento  = dto.FechaVencimiento,
            LecturaHasta      = dto.LecturaHasta,
            NumeroInicial     = dto.NumeroInicial,
            // El mes generado con un código equivalente (VA002 para E006) no se vuelve a cobrar.
            ConceptosEquivalentes = ConceptosEquivalentes.Con(dto.CConcepto).Skip(1).ToList(),
            Lineas            = dto.Lineas.Select(l => new GenerarGastoMantenimientoLinea
            {
                Puesto = l.Puesto,
                Reg    = l.Reg,
                Piso   = l.Piso,
                Monto  = l.Monto,
            }).ToList(),
        };

        var res = await _repo.GenerarDeudaAsync(empresaId, request, ct);

        var mensaje = res.Insertadas > 0
            ? $"Se generaron {res.Insertadas} recibo(s) de {dto.Concepto}."
            : "No se generó ningún recibo.";
        if (res.Omitidas > 0)
            mensaje += $" {res.Omitidas} tienda(s) ya tenían este concepto en el período y se omitieron.";

        return new GenerarGastoResultadoDto
        {
            Insertadas = res.Insertadas,
            Omitidas   = res.Omitidas,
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

    public async Task<IReadOnlyList<PadronLuzItemDto>> ObtenerPadronConLecturasAsync(
        int empresaId, CancellationToken ct = default)
    {
        var items = await _repo.ObtenerPadronConLecturasAsync(empresaId, ct);
        return items.Select(i => new PadronLuzItemDto
        {
            Puesto          = i.Puesto,
            PisoNombre      = i.PisoNombre,
            Nombre          = i.Nombre,
            Reg             = i.Reg,
            Situacion       = i.Situacion,
            LecturaAnterior = i.LecturaAnterior,
            LecturaActual   = i.LecturaActual,
            Consumo         = i.Consumo,
            Luz             = i.Luz,
            MarcaLuz        = i.MarcaLuz,
        }).ToList();
    }

    public Task<int> ActualizarLecturasAsync(int empresaId, ActualizarLecturasDto dto, CancellationToken ct = default)
    {
        ValidarFactor(dto.Factor);
        ValidarPeriodoYLecturas(dto);
        var lineas = dto.Lineas.Select(l => (l.Puesto, l.LecturaActual));
        return _repo.ActualizarLecturasAsync(empresaId, dto.Factor, dto.Anno, dto.Mes, lineas, ct);
    }

    /// <summary>
    /// El importe se guarda como consumo x factor. Con un factor negativo quedaba un
    /// cargo en negativo (una tienda quedo con Luz = -2450.00 en pruebas), que es la
    /// galeria debiendole al inquilino. Con factor 0 el consumo no se cobra.
    /// </summary>
    private static void ValidarFactor(decimal factor)
    {
        if (factor <= 0)
            throw new ArgumentException("El factor debe ser mayor a cero: es el precio por unidad de consumo.");
    }

    /// <summary>Mes −1 o 0, año 0 y lecturas negativas se guardaban tal cual (B-07 del CODIGO 123).</summary>
    private static void ValidarPeriodoYLecturas(ActualizarLecturasDto dto)
        => ReglasDeDatos.Exigir(
            ReglasDeDatos.MotivoMes(dto.Mes),
            ReglasDeDatos.MotivoAnno(dto.Anno),
            dto.Lineas.Select(l => ReglasDeDatos.MotivoLectura(l.LecturaActual)).FirstOrDefault(m => m is not null));

    public async Task<IReadOnlyList<PadronAguaItemDto>> ObtenerPadronConLecturasAguaAsync(
        int empresaId, CancellationToken ct = default)
    {
        var items = await _repo.ObtenerPadronConLecturasAguaAsync(empresaId, ct);
        return items.Select(i => new PadronAguaItemDto
        {
            Puesto               = i.Puesto,
            PisoNombre           = i.PisoNombre,
            Nombre               = i.Nombre,
            Reg                  = i.Reg,
            Situacion            = i.Situacion,
            LecturaAguaAnterior  = i.LecturaAguaAnterior,
            LecturaAguaActual    = i.LecturaAguaActual,
            ConsumoAgua          = i.ConsumoAgua,
            Agua                 = i.Agua,
            MarcaAgua            = i.MarcaAgua,
        }).ToList();
    }

    /// <summary>Guarda las lecturas con el factor; si el factor cambió, queda en el histórico con el usuario.</summary>
    public Task<int> ActualizarLecturasAguaAsync(
        int empresaId, ActualizarLecturasDto dto, string usuario, CancellationToken ct = default)
    {
        ValidarFactor(dto.Factor);
        ValidarPeriodoYLecturas(dto);
        var lineas = dto.Lineas.Select(l => (l.Puesto, l.LecturaActual));
        return _repo.ActualizarLecturasAguaAsync(empresaId, dto.Factor, dto.Anno, dto.Mes, lineas, usuario, ct);
    }

    /// <summary>
    /// El factor con que abre la pantalla: el último del histórico. Sin histórico (lecturas guardadas antes de
    /// que existiera) se deduce de ellas, para no volver a arrancar en 1.00 (B-51).
    /// </summary>
    public async Task<FactorAguaDto> ObtenerFactorAguaAsync(int empresaId, CancellationToken ct = default)
    {
        var historial = await _repo.ObtenerHistorialFactorAsync(
            empresaId, ReglasFactorServicio.Agua, ReglasFactorServicio.MaximoHistorial, ct);
        var dto = new FactorAguaDto
        {
            Historial = historial.Select(h => new FactorServicioDto
            {
                Factor        = h.Factor,
                Usuario       = h.Usuario,
                FechaRegistro = h.FechaRegistro,
                Origen        = "HISTORIAL",
            }).ToList(),
        };

        if (dto.Historial.Count > 0)
        {
            dto.Actual = dto.Historial[0];
            return dto;
        }

        var deducido = ReglasFactorServicio.Deducir(await _repo.ObtenerConsumosAguaAsync(empresaId, ct));
        if (deducido is not null)
            dto.Actual = new FactorServicioDto { Factor = deducido.Value, Origen = "LECTURAS" };
        return dto;
    }
}
