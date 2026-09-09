using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;

namespace GaleriaApi.Application.Services;

public sealed class GastoMantenimientoService : IGastoMantenimientoService
{
    private readonly IGastoMantenimientoRepository _repo;

    public GastoMantenimientoService(IGastoMantenimientoRepository repo)
    {
        _repo = repo;
    }

    public async Task<IReadOnlyList<GastoMantenimientoItemDto>> ObtenerPadronAsync(
        int empresaId, CancellationToken ct = default)
    {
        var items = await _repo.ObtenerPadronAsync(empresaId, ct);
        return items.Select(i => new GastoMantenimientoItemDto
        {
            Puesto     = i.Puesto,
            PisoNombre = i.PisoNombre,
            Nombre     = i.Nombre,
            Metraje    = i.Metraje,
            Varios     = i.Varios,
            Situacion  = i.Situacion,
            Reg        = i.Reg,
            TieneLibre = !string.IsNullOrWhiteSpace(i.Libre)
                      || string.Equals(i.Nombre?.Trim(), "LIBRE", StringComparison.OrdinalIgnoreCase),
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

    public async Task<int> GenerarDeudaAsync(
        int empresaId, GenerarGastoMantenimientoDto dto, CancellationToken ct = default)
    {
        if (dto.Lineas.Count == 0)
            throw new ArgumentException("Debe incluir al menos una línea marcada.");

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
            Lineas            = dto.Lineas.Select(l => new GenerarGastoMantenimientoLinea
            {
                Puesto = l.Puesto,
                Reg    = l.Reg,
                Piso   = l.Piso,
                Monto  = l.Monto,
            }).ToList(),
        };

        return await _repo.GenerarDeudaAsync(empresaId, request, ct);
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

    public Task<int> ActualizarLecturasAguaAsync(int empresaId, ActualizarLecturasDto dto, CancellationToken ct = default)
    {
        ValidarFactor(dto.Factor);
        var lineas = dto.Lineas.Select(l => (l.Puesto, l.LecturaActual));
        return _repo.ActualizarLecturasAguaAsync(empresaId, dto.Factor, dto.Anno, dto.Mes, lineas, ct);
    }
}
