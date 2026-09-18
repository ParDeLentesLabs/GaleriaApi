using System.Globalization;
using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Reglas del cálculo de arbitrios, lo que la administración paga por cada tienda: metraje × factor
/// para todas las tiendas y guardados que reemplazan al anterior del período. Los importes van
/// como texto para no arrastrar errores de double.
/// </summary>
public class ArbitriosTests
{
    private static decimal D(string valor) => decimal.Parse(valor, CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("37.54", "1.10", "41.29")]     // 41.294
    [InlineData("23.96", "5", "119.80")]
    [InlineData("10", "1.0005", "10.01")]      // 10.005: redondeo comercial, no bancario
    [InlineData("103.31", "1.0842", "112.01")] // 112.0087
    [InlineData("0", "1.5", "0")]              // sin metraje no hay arbitrio
    [InlineData("-3", "1.5", "0")]
    [InlineData("25", "0", "0")]               // sin factor tampoco
    public void CalcularMonto_EsMetrajePorFactorRedondeadoACentimos(string metraje, string factor, string esperado)
    {
        Assert.Equal(D(esperado), Arbitrios.CalcularMonto(D(metraje), D(factor)));
    }

    [Theory]
    [InlineData("37.54", "1.1155", "42")]      // 41.875…
    [InlineData("23.96", "1.1155", "27")]      // 26.727…
    [InlineData("10", "1.05", "11")]           // 10.5
    [InlineData("30", "2.31", "70")]           // 69.30: hacia arriba, como arbitrio.scx (ceiling)
    [InlineData("20", "3.45", "69")]           // 69.00 exacto se queda
    [InlineData("10", "1.0004", "10")]         // 10.004 se guarda 10.00 antes del ceiling
    [InlineData("0", "1.5", "0")]
    public void CalcularMonto_ConRedondeo_EsAlSolEnteroSiguiente(string metraje, string factor, string esperado)
    {
        Assert.Equal(D(esperado), Arbitrios.CalcularMonto(D(metraje), D(factor), redondear: true));
    }

    [Fact]
    public void Planificar_ConRedondeo_RedondeaTambienLoEscritoAMano()
    {
        var ajustes = new Dictionary<int, decimal> { [1] = D("99.50") };
        var plan = Arbitrios.Planificar([new(1, D("20")), new(2, D("37.54"))], D("1.1155"), ajustes, null, redondear: true);

        Assert.Equal(D("100"), plan[0].MontoFinal);    // 99.50 → 100
        Assert.Equal(D("42"), plan[1].MontoCalculado); // 41.875… → 42
        Assert.Equal(D("42"), plan[1].MontoFinal);
    }

    [Fact]
    public void Planificar_ConRedondeo_UnImportePequeno_SubeAlSolEntero()
    {
        // Hacia arriba nada positivo queda en cero: 0.40 se registra como 1.
        var ajustes = new Dictionary<int, decimal> { [1] = D("0.40") };
        var plan = Arbitrios.Planificar([new(1, D("20"))], D("1"), ajustes, null, redondear: true);

        Assert.Equal(D("1"), Assert.Single(plan).MontoFinal);
    }

    [Fact]
    public void FactorDesdeTotal_RepartePorMetro_ComoElSistemaAnterior()
    {
        // 5,000 soles entre 4,553.99 m² = 1.09794… → 1.0979
        Assert.Equal(D("1.0979"), Arbitrios.FactorDesdeTotal(D("5000"), D("4553.99")));
        Assert.Equal(0m, Arbitrios.FactorDesdeTotal(D("5000"), 0m));
        Assert.Equal(0m, Arbitrios.FactorDesdeTotal(0m, D("100")));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("10000.0001")]
    [InlineData("1.23456")]        // cinco decimales
    public void ValidarFactor_RechazaValoresImposibles(string factor)
    {
        Assert.Throws<ArgumentException>(() => Arbitrios.ValidarFactor(D(factor)));
    }

    [Theory]
    [InlineData("1.25")]
    [InlineData("0.0001")]
    [InlineData("10000")]
    [InlineData("1.25000")]        // ceros de más no son decimales de más
    public void ValidarFactor_AceptaValoresRazonables(string factor)
    {
        Arbitrios.ValidarFactor(D(factor));
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("12.345")]
    [InlineData("1000000.01")]
    public void ValidarAjuste_RechazaImportesImposibles(string monto)
    {
        Assert.Throws<ArgumentException>(() => Arbitrios.ValidarAjuste(D(monto)));
    }

    [Fact]
    public void ValidarAjuste_AceptaCero_ParaDejarUnaTiendaSinArbitrio()
    {
        Arbitrios.ValidarAjuste(0m);
    }

    [Fact]
    public void Planificar_ConImporte_RegistraElCalculado()
    {
        var plan = Arbitrios.Planificar([new(1, D("20"))], D("1.5"), null);

        var linea = Assert.Single(plan);
        Assert.Equal(Arbitrios.Resultados.Generada, linea.Resultado);
        Assert.Equal(D("30"), linea.MontoCalculado);
        Assert.Equal(D("30"), linea.MontoFinal);
    }

    [Fact]
    public void Planificar_ElImporteEscritoReemplazaAlCalculado_SinBorrarlo()
    {
        var ajustes = new Dictionary<int, decimal> { [1] = D("90") };
        var plan = Arbitrios.Planificar([new(1, D("0"))], D("1.5"), ajustes);

        var linea = Assert.Single(plan);
        Assert.Equal(Arbitrios.Resultados.Generada, linea.Resultado);
        Assert.Equal(0m, linea.MontoCalculado);        // sin metraje el cálculo da cero…
        Assert.Equal(D("90"), linea.MontoFinal);       // …pero se registra lo escrito
    }

    [Fact]
    public void Planificar_ImporteCero_NoRegistraArbitrio()
    {
        var ajustes = new Dictionary<int, decimal> { [1] = 0m };
        var plan = Arbitrios.Planificar([new(1, D("20"))], D("1.5"), ajustes);

        var linea = Assert.Single(plan);
        Assert.Equal(Arbitrios.Resultados.SinMonto, linea.Resultado);
        Assert.Equal(D("30"), linea.MontoCalculado);
    }

    [Fact]
    public void Planificar_SinMetraje_QuedaConImporteCero()
    {
        var plan = Arbitrios.Planificar([new(1, 0m)], D("1.5"), null);

        Assert.Equal(Arbitrios.Resultados.SinMonto, Assert.Single(plan).Resultado);
    }

    [Fact]
    public void Planificar_RespetaElOrdenYCubreTodasLasTiendas()
    {
        var excluidas = new HashSet<int> { 2 };
        var plan = Arbitrios.Planificar([new(3, D("10")), new(1, 0m), new(2, D("10"))], D("2"), null, excluidas);

        Assert.Equal([3, 1, 2], plan.Select(l => l.TiendaId));
        Assert.Equal(
            [Arbitrios.Resultados.Generada, Arbitrios.Resultados.SinMonto, Arbitrios.Resultados.Excluida],
            plan.Select(l => l.Resultado));
    }

    [Fact]
    public void Planificar_Desmarcada_ConservaSuImporteEnElHistorial()
    {
        var excluidas = new HashSet<int> { 1 };
        var plan = Arbitrios.Planificar([new(1, D("20"))], D("1.5"), null, excluidas);

        var linea = Assert.Single(plan);
        Assert.Equal(Arbitrios.Resultados.Excluida, linea.Resultado);
        Assert.Equal(D("30"), linea.MontoFinal);
    }

    [Fact]
    public void Planificar_DesmarcadaYSinImporte_CuentaComoDesmarcada()
    {
        var excluidas = new HashSet<int> { 1 };
        var plan = Arbitrios.Planificar([new(1, 0m)], D("1.5"), null, excluidas);

        Assert.Equal(Arbitrios.Resultados.Excluida, Assert.Single(plan).Resultado);
    }

    private static IReadOnlyList<ArbitrioPlanLinea> Plan(params (int Tienda, string Monto, string Resultado)[] lineas) =>
        lineas.Select(l => new ArbitrioPlanLinea(l.Tienda, D(l.Monto), D(l.Monto), l.Resultado)).ToList();

    private static Dictionary<int, ArbitrioGuardado> Foto(params (int Tienda, string Monto, string Resultado)[] lineas) =>
        lineas.ToDictionary(l => l.Tienda, l => new ArbitrioGuardado(l.Resultado, D(l.Monto)));

    private const string Registrada = Arbitrios.Resultados.Generada;
    private const string Desmarcada = Arbitrios.Resultados.Excluida;

    [Fact]
    public void CambiaRespectoDe_LoMismoQueLoGuardado_NoCambia()
    {
        var plan = Plan((1, "30", Registrada), (2, "15", Desmarcada));
        Assert.False(Arbitrios.CambiaRespectoDe(plan, Foto((1, "30", Registrada), (2, "15", Desmarcada))));
    }

    [Fact]
    public void CambiaRespectoDe_OtroImporte_Cambia()
    {
        var plan = Plan((1, "31", Registrada));
        Assert.True(Arbitrios.CambiaRespectoDe(plan, Foto((1, "30", Registrada))));
    }

    [Fact]
    public void CambiaRespectoDe_MarcarODesmarcar_Cambia()
    {
        Assert.True(Arbitrios.CambiaRespectoDe(Plan((1, "30", Desmarcada)), Foto((1, "30", Registrada))));
        Assert.True(Arbitrios.CambiaRespectoDe(Plan((1, "30", Registrada)), Foto((1, "30", Desmarcada))));
    }

    [Fact]
    public void CambiaRespectoDe_ElImporteDeUnaQueSigueDesmarcada_NoCuenta()
    {
        Assert.False(Arbitrios.CambiaRespectoDe(Plan((1, "99", Desmarcada)), Foto((1, "30", Desmarcada))));
    }

    [Fact]
    public void CambiaRespectoDe_TiendaQueEntraOSale_Cambia()
    {
        var foto = Foto((1, "30", Registrada));
        Assert.True(Arbitrios.CambiaRespectoDe(Plan((1, "30", Registrada), (2, "10", Registrada)), foto));
        Assert.True(Arbitrios.CambiaRespectoDe(Plan((2, "30", Registrada)), foto));
    }

    [Fact]
    public void CambiaRespectoDe_GuardadoDeCuandoSeCargabaAlInquilino_CuentaComoRegistrada()
    {
        var foto = Foto((1, "30", Arbitrios.Resultados.YaGenerada), (2, "12", Arbitrios.Resultados.SinContrato));
        Assert.False(Arbitrios.CambiaRespectoDe(Plan((1, "30", Registrada), (2, "12", Registrada)), foto));
    }

    [Theory]
    [InlineData("SETIEMBRE 2026")]
    [InlineData("setiembre 2026")]
    [InlineData("  Setiembre   2026 ")]
    [InlineData("SEPTIEMBRE 2026")]        // como lo escribe mucha gente
    public void ConfirmacionValida_AceptaElPeriodoEscritoDeCualquierForma(string texto)
    {
        Assert.True(Arbitrios.ConfirmacionValida(texto, 9, 2026));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("SETIEMBRE")]              // falta el año
    [InlineData("SETIEMBRE 2025")]         // otro año
    [InlineData("OCTUBRE 2026")]           // otro mes
    [InlineData("GUARDAR")]
    public void ConfirmacionValida_RechazaTodoLoQueNoSeaElPeriodo(string? texto)
    {
        Assert.False(Arbitrios.ConfirmacionValida(texto, 9, 2026));
    }

    [Fact]
    public void NombrePeriodo_EsLoQueSeMuestraYLoQueSePideEscribir()
    {
        Assert.Equal("Octubre 2027", Arbitrios.NombrePeriodo(10, 2027));
        Assert.True(Arbitrios.ConfirmacionValida("octubre 2027", 10, 2027));
    }
}
