using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;

namespace GaleriaApi.Application.Services;

public sealed class RecibosMantenimientoService : IRecibosMantenimientoService
{
    internal static readonly string[] Meses =
    [
        "ENERO", "FEBRERO", "MARZO", "ABRIL", "MAYO", "JUNIO",
        "JULIO", "AGOSTO", "SETIEMBRE", "OCTUBRE", "NOVIEMBRE", "DICIEMBRE",
    ];

    private readonly IRecibosMantenimientoRepository _repository;
    private readonly IEmpresaRepository _empresaRepository;
    private readonly IEnergiaRepository _energiaRepository;

    public RecibosMantenimientoService(
        IRecibosMantenimientoRepository repository,
        IEmpresaRepository empresaRepository,
        IEnergiaRepository energiaRepository)
    {
        _repository = repository;
        _empresaRepository = empresaRepository;
        _energiaRepository = energiaRepository;
    }

    public async Task<CuadroMantenimientoDto> ObtenerCuadroAsync(
        int usuarioId, int empresaId, int mes, int anno, CancellationToken cancellationToken = default)
    {
        if (!await _empresaRepository.UsuarioTieneAccesoAsync(usuarioId, empresaId))
        {
            throw new UnauthorizedAccessException("Usuario sin acceso a la galeria seleccionada.");
        }

        if (mes is < 1 or > 12)
        {
            throw new ArgumentException("El mes debe estar entre 1 y 12.");
        }

        if (anno is < 2000 or > 2100)
        {
            throw new ArgumentException("El año no es válido.");
        }

        var cuadro = await _repository.ObtenerCuadroAsync(empresaId, mes, anno, cancellationToken);
        // El factor de luz es el de la pantalla de Energía: el cuadro impreso muestra kW x factor.
        var energia = await _energiaRepository.ObtenerConfiguracionAsync(empresaId, cancellationToken);
        return Map(cuadro, energia.Factor);
    }

    internal static CuadroMantenimientoDto Map(CuadroMantenimientoResultado cuadro, decimal factorLuz = 0m) => new()
    {
        Mes = cuadro.Mes,
        Anno = cuadro.Anno,
        Periodo = $"{Meses[cuadro.Mes - 1]} {cuadro.Anno}",
        LecturaHasta = cuadro.LecturaHasta,
        UltimoDiaPago = cuadro.UltimoDiaPago,
        CorteLuz = cuadro.UltimoDiaPago?.AddDays(1),
        FactorLuz = factorLuz,
        Conceptos = cuadro.Conceptos
            .Select(c => new ConceptoCuadroDto { Clave = c.Clave, Codigo = c.Codigo, Nombre = c.Nombre })
            .ToList(),
        Filas = cuadro.Filas.Select(f => new FilaCuadroDto
        {
            PadronId = f.PadronId,
            Tienda = f.Tienda,
            Reg = f.Reg,
            Nombre = f.Nombre,
            Piso = f.Piso,
            PisoOrden = f.PisoOrden,
            Dni = f.Dni,
            Ruc = f.Ruc,
            RepresentanteLegal = f.RepresentanteLegal,
            Situacion = f.Situacion,
            LecturaAnterior = f.LecturaAnterior,
            LecturaActual = f.LecturaActual,
            Consumo = f.Consumo,
            Montos = f.Calculo.Montos,
            TotalMes = f.Calculo.TotalMes,
            CargosAnteriores = f.Calculo.CargosAnteriores,
            TotalDeuda = f.Calculo.TotalDeuda,
            Cobrado = f.Calculo.Cobrado,
            Descuento = f.Calculo.Descuento,
            SaldoAnterior = f.Calculo.SaldoAnterior,
            SaldoMes = f.Calculo.SaldoMes,
            PorCobrar = f.Calculo.PorCobrar,
            UltimoDiaPago = f.Calculo.UltimoDiaPago ?? cuadro.UltimoDiaPago,
            CorteLuz = (f.Calculo.UltimoDiaPago ?? cuadro.UltimoDiaPago)?.AddDays(1),
            LecturaHasta = f.Calculo.LecturaHasta ?? cuadro.LecturaHasta,
            TieneCargoMes = f.Calculo.TieneCargoMes,
        }).ToList(),
    };
}
