using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Services;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// B-51 del CODIGO 123: la pantalla de agua arrancaba siempre con el factor en 1.00 y el factor no se guardaba.
/// Ahora cada cambio queda en un histórico con quién lo hizo, y la pantalla abre con el último; sin histórico,
/// con el que se deduce de las lecturas ya guardadas.
/// </summary>
public class FactorAguaTests
{
    private const int Empresa = 3;

    [Theory]
    [InlineData(null, 2.50, true)]
    [InlineData(2.50, 2.50, false)]
    [InlineData(2.50, 2.80, true)]
    public void Se_anota_solo_si_no_habia_o_cambio(double? ultimo, double nuevo, bool anotar)
        => Assert.Equal(anotar, ReglasFactorServicio.HayQueAnotar((decimal?)ultimo, (decimal)nuevo));

    [Fact]
    public void El_mismo_factor_con_otros_decimales_no_es_un_cambio()
        // La base lo devuelve con cuatro decimales (2.5000) y la pantalla lo manda con dos (2.50).
        => Assert.False(ReglasFactorServicio.HayQueAnotar(2.5000m, 2.50m));

    [Fact]
    public void Sin_historico_se_deduce_el_factor_mas_repetido_de_las_lecturas()
    {
        // Como en la copia del QA: importes guardados a 2.50 por m³ y una tienda cobrada a otro precio.
        var lecturas = new (decimal, decimal)[] { (12m, 30m), (15m, 37.50m), (18m, 45m), (10m, 20m), (0m, 0m) };

        Assert.Equal(2.50m, ReglasFactorServicio.Deducir(lecturas));
    }

    [Fact]
    public void Sin_lecturas_con_consumo_no_se_inventa_un_factor()
        => Assert.Null(ReglasFactorServicio.Deducir([(0m, 0m), (5m, 0m)]));

    [Fact]
    public async Task La_pantalla_abre_con_el_ultimo_del_historico()
    {
        var repo = new FakeGastoMantenimientoRepository();
        repo.Historial.Add(new FactorServicioRegistro { Id = 1, Servicio = "AGUA", Factor = 2.50m, Usuario = "rosa", FechaRegistro = new DateTime(2026, 9, 1, 10, 0, 0) });
        repo.Historial.Add(new FactorServicioRegistro { Id = 2, Servicio = "AGUA", Factor = 2.80m, Usuario = "juan", FechaRegistro = new DateTime(2026, 10, 4, 9, 30, 0) });
        repo.Consumos.Add((12m, 30m));

        var dto = await new GastoMantenimientoService(repo).ObtenerFactorAguaAsync(Empresa);

        Assert.NotNull(dto.Actual);
        Assert.Equal(2.80m, dto.Actual!.Factor);
        Assert.Equal("juan", dto.Actual.Usuario);
        Assert.Equal("HISTORIAL", dto.Actual.Origen);
        Assert.Equal(new[] { 2.80m, 2.50m }, dto.Historial.Select(h => h.Factor));
    }

    [Fact]
    public async Task Sin_historico_abre_con_el_deducido_y_lo_dice()
    {
        var repo = new FakeGastoMantenimientoRepository();
        repo.Consumos.AddRange([(12m, 30m), (15m, 37.50m)]);

        var dto = await new GastoMantenimientoService(repo).ObtenerFactorAguaAsync(Empresa);

        Assert.Equal(2.50m, dto.Actual!.Factor);
        Assert.Equal("LECTURAS", dto.Actual.Origen);
        Assert.Null(dto.Actual.FechaRegistro);
        Assert.Empty(dto.Historial);
    }

    [Fact]
    public async Task Sin_historico_ni_lecturas_no_hay_factor_actual()
    {
        var dto = await new GastoMantenimientoService(new FakeGastoMantenimientoRepository()).ObtenerFactorAguaAsync(Empresa);

        Assert.Null(dto.Actual);
    }

    [Fact]
    public async Task Al_guardar_lecturas_el_factor_viaja_con_quien_guardo()
    {
        var repo = new FakeGastoMantenimientoRepository();
        var dto = new ActualizarLecturasDto
        {
            Factor = 2.80m, Anno = 2026, Mes = 10,
            Lineas = [new ActualizarLecturaLineaDto { Puesto = "101", LecturaActual = 69m }],
        };

        await new GastoMantenimientoService(repo).ActualizarLecturasAguaAsync(Empresa, dto, "juan");

        var (factor, usuario) = Assert.Single(repo.GuardadosAgua);
        Assert.Equal(2.80m, factor);
        Assert.Equal("juan", usuario);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Un_factor_cero_o_negativo_no_se_guarda(double factor)
    {
        var repo = new FakeGastoMantenimientoRepository();
        var dto = new ActualizarLecturasDto
        {
            Factor = (decimal)factor, Anno = 2026, Mes = 10,
            Lineas = [new ActualizarLecturaLineaDto { Puesto = "101", LecturaActual = 69m }],
        };

        await Assert.ThrowsAsync<ArgumentException>(
            () => new GastoMantenimientoService(repo).ActualizarLecturasAguaAsync(Empresa, dto, "juan"));
        Assert.Empty(repo.GuardadosAgua);
    }

    private sealed class FakeGastoMantenimientoRepository : IGastoMantenimientoRepository
    {
        public List<FactorServicioRegistro> Historial { get; } = [];
        public List<(decimal Consumo, decimal Importe)> Consumos { get; } = [];
        public List<(decimal Factor, string Usuario)> GuardadosAgua { get; } = [];

        public Task<int> ActualizarLecturasAguaAsync(int empresaId, decimal factor, int anno, int mes,
            IEnumerable<(string Puesto, decimal LecturaActual)> lineas, string usuario, CancellationToken ct = default)
        {
            GuardadosAgua.Add((factor, usuario));
            return Task.FromResult(lineas.Count());
        }

        public Task<IReadOnlyList<FactorServicioRegistro>> ObtenerHistorialFactorAsync(int empresaId, string servicio, int maximo, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<FactorServicioRegistro>>(
                Historial.Where(h => h.Servicio == servicio).OrderByDescending(h => h.Id).Take(maximo).ToList());

        public Task<IReadOnlyList<(decimal Consumo, decimal Importe)>> ObtenerConsumosAguaAsync(int empresaId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<(decimal Consumo, decimal Importe)>>(Consumos);

        public Task<IReadOnlyList<GastoMantenimientoItem>> ObtenerPadronAsync(int empresaId, int? mes, int? anno, string? cconcepto, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<ConceptoMantenimiento>> ObtenerConceptosAsync(int empresaId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<int> ObtenerProximoReciboAsync(int empresaId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyDictionary<string, decimal>> ObtenerMontosMesAnteriorAsync(int empresaId, int mes, int anno, string cconcepto, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<GenerarGastoMantenimientoResultado> GenerarDeudaAsync(int empresaId, GenerarGastoMantenimientoRequest request, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<PadronLuzItem>> ObtenerPadronConLecturasAsync(int empresaId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<int> ActualizarLecturasAsync(int empresaId, decimal factor, int anno, int mes, IEnumerable<(string Puesto, decimal LecturaActual)> lineas, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<PadronAguaItem>> ObtenerPadronConLecturasAguaAsync(int empresaId, CancellationToken ct = default) => throw new NotImplementedException();
    }
}
