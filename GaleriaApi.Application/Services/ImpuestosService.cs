using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;

namespace GaleriaApi.Application.Services;

public sealed class ImpuestosService : IImpuestosService
{
    private static readonly string[] _meses =
    [
        "", "Enero","Febrero","Marzo","Abril","Mayo","Junio",
        "Julio","Agosto","Septiembre","Octubre","Noviembre","Diciembre"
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

        var existente = await _repo.ObtenerPeriodoAsync(empresaId, dto.Anio, dto.Mes, ct);
        if (existente is not null)
            throw new InvalidOperationException($"Ya existe un periodo para {_meses[dto.Mes]} {dto.Anio}.");

        var entity = new PeriodoImpuesto
        {
            EmpresaId   = empresaId,
            Anio        = dto.Anio,
            Mes         = dto.Mes,
            Descripcion = string.IsNullOrWhiteSpace(dto.Descripcion)
                ? $"{_meses[dto.Mes]} {dto.Anio}"
                : dto.Descripcion.Trim(),
        };
        entity.PeriodoId = await _repo.InsertarPeriodoAsync(entity, ct);
        return MapPeriodo(entity);
    }

    public async Task<PeriodoImpuestoDto> CerrarPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default)
    {
        var filas = await _repo.CerrarPeriodoAsync(periodoId, empresaId, ct);
        if (filas == 0)
            throw new InvalidOperationException("Periodo no encontrado o ya estaba cerrado.");

        var periodo = await _repo.ListarPeriodosAsync(empresaId, ct);
        var found = periodo.FirstOrDefault(p => p.PeriodoId == periodoId)
            ?? throw new InvalidOperationException("Periodo no encontrado.");
        return MapPeriodo(found);
    }

    public async Task<PeriodoImpuestoDto> ReabrirPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default)
    {
        var filas = await _repo.ReabrirPeriodoAsync(periodoId, empresaId, ct);
        if (filas == 0)
            throw new InvalidOperationException("Periodo no encontrado o ya estaba abierto.");

        var periodos = await _repo.ListarPeriodosAsync(empresaId, ct);
        var found = periodos.FirstOrDefault(p => p.PeriodoId == periodoId)
            ?? throw new InvalidOperationException("Periodo no encontrado.");
        return MapPeriodo(found);
    }

    public async Task<ResumenImpuestoPeriodoDto> GenerarArrendamientoAsync(int periodoId, int empresaId, CancellationToken ct = default)
    {
        var constantes = await _repo.ObtenerConstantesAsync(empresaId, ct)
            ?? new ConstanteImpuesto { EmpresaId = empresaId };

        await _repo.GenerarArrendamientoAsync(periodoId, empresaId, constantes.PorcentajeRenta, constantes.PorcentajeIGV, ct);
        return await ObtenerResumenPeriodoAsync(periodoId, empresaId, ct);
    }

    public async Task<ResumenImpuestoPeriodoDto> ObtenerResumenPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default)
    {
        var periodos = await _repo.ListarPeriodosAsync(empresaId, ct);
        var periodo = periodos.FirstOrDefault(p => p.PeriodoId == periodoId)
            ?? throw new InvalidOperationException("Periodo no encontrado.");

        var detalle = await _repo.ListarArrendamientoAsync(periodoId, empresaId, ct);
        var dtos = detalle.Select(a => new ArrendamientoDto
        {
            ArrendamientoId = a.ArrendamientoId,
            Tienda          = a.Tienda,
            Nombre          = a.Nombre,
            Piso            = a.Piso,
            MontoBruto      = a.MontoBruto,
            IGV             = a.IGV,
            MontoNeto       = a.MontoNeto,
            ImpuestoRenta   = a.ImpuestoRenta,
            Estado          = a.Estado,
            FechaCalculo    = a.FechaCalculo,
        }).ToList();

        return new ResumenImpuestoPeriodoDto
        {
            Periodo           = MapPeriodo(periodo),
            Detalle           = dtos,
            TotalMontoBruto   = dtos.Sum(d => d.MontoBruto),
            TotalIGV          = dtos.Sum(d => d.IGV),
            TotalMontoNeto    = dtos.Sum(d => d.MontoNeto),
            TotalImpuestoRenta = dtos.Sum(d => d.ImpuestoRenta),
            CantidadTiendas  = dtos.Count,
        };
    }

    public async Task<CargarHistoricosResultadoDto> CargarHistoricosAsync(int empresaId, CancellationToken ct = default)
    {
        var constantes = await _repo.ObtenerConstantesAsync(empresaId, ct)
            ?? new ConstanteImpuesto { EmpresaId = empresaId };

        var mesesConDatos    = await _repo.ListarMesesConMovimientoAsync(empresaId, ct);
        var periodosExist    = await _repo.ListarPeriodosAsync(empresaId, ct);
        var existentesSet    = periodosExist.Select(p => (p.Anio, p.Mes)).ToHashSet();

        int creados = 0, omitidos = 0, calculados = 0;
        var detalle = new List<string>();

        foreach (var (anio, mes) in mesesConDatos)
        {
            if (existentesSet.Contains((anio, mes)))
            {
                omitidos++;
                detalle.Add($"{_meses[mes]} {anio} — ya existía, omitido");
                continue;
            }

            var entity = new PeriodoImpuesto
            {
                EmpresaId   = empresaId,
                Anio        = anio,
                Mes         = mes,
                Descripcion = $"{_meses[mes]} {anio}",
            };
            entity.PeriodoId = await _repo.InsertarPeriodoAsync(entity, ct);
            creados++;

            await _repo.GenerarArrendamientoAsync(entity.PeriodoId, empresaId, constantes.PorcentajeRenta, constantes.PorcentajeIGV, ct);
            calculados++;

            // Los periodos quedan ABIERTOS: cerrarlos aqui impedia corregir un calculo,
            // porque el cierre no se podia deshacer.
            detalle.Add($"{_meses[mes]} {anio} — creado y calculado ✓");
        }

        return new CargarHistoricosResultadoDto
        {
            PeriodosCreados    = creados,
            PeriodosOmitidos   = omitidos,
            PeriodosCalculados = calculados,
            Detalle            = detalle,
        };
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

    private PeriodoImpuestoDto MapPeriodo(PeriodoImpuesto e) => new()
    {
        PeriodoId     = e.PeriodoId,
        Anio          = e.Anio,
        Mes           = e.Mes,
        Descripcion   = e.Descripcion,
        Estado        = e.Estado,
        FechaCreacion = e.FechaCreacion,
        FechaCierre   = e.FechaCierre,
        NombreMes     = e.Mes >= 1 && e.Mes <= 12 ? _meses[e.Mes] : string.Empty,
    };
}
