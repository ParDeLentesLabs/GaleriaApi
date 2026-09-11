using System.Globalization;
using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Reglas del cálculo de arbitrios: metraje × factor para todas las tiendas, y deuda solo
/// donde hay contrato. Los importes van como texto para no arrastrar errores de double.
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
    public void ValidarAjuste_AceptaCero_ParaDejarUnaTiendaSinCobrar()
    {
        Arbitrios.ValidarAjuste(0m);
    }

    [Fact]
    public void Planificar_ConContratoEImporte_GeneraConElCalculado()
    {
        var plan = Arbitrios.Planificar([new(1, D("20"), true, false)], D("1.5"), null);

        var linea = Assert.Single(plan);
        Assert.Equal(Arbitrios.Resultados.Generada, linea.Resultado);
        Assert.Equal(D("30"), linea.MontoCalculado);
        Assert.Equal(D("30"), linea.MontoFinal);
    }

    [Fact]
    public void Planificar_SinContrato_SeCalculaPeroNoSeGenera()
    {
        var plan = Arbitrios.Planificar([new(1, D("20"), false, false)], D("1.5"), null);

        var linea = Assert.Single(plan);
        Assert.Equal(Arbitrios.Resultados.SinContrato, linea.Resultado);
        Assert.Equal(D("30"), linea.MontoCalculado);   // el importe queda en el histórico
    }

    [Fact]
    public void Planificar_SinContrato_MandaAunqueLaTiendaTengaElCargoDelMes()
    {
        // Una tienda que dejó de tener contrato pero conserva el cargo de un contrato anterior.
        var plan = Arbitrios.Planificar([new(1, D("20"), false, true)], D("1.5"), null);

        Assert.Equal(Arbitrios.Resultados.SinContrato, Assert.Single(plan).Resultado);
    }

    [Fact]
    public void Planificar_YaGenerada_NoSeDuplica()
    {
        var plan = Arbitrios.Planificar([new(1, D("20"), true, true)], D("1.5"), null);

        Assert.Equal(Arbitrios.Resultados.YaGenerada, Assert.Single(plan).Resultado);
    }

    [Fact]
    public void Planificar_ElImporteEscritoReemplazaAlCalculado_SinBorrarlo()
    {
        var ajustes = new Dictionary<int, decimal> { [1] = D("90") };
        var plan = Arbitrios.Planificar([new(1, D("0"), true, false)], D("1.5"), ajustes);

        var linea = Assert.Single(plan);
        Assert.Equal(Arbitrios.Resultados.Generada, linea.Resultado);
        Assert.Equal(0m, linea.MontoCalculado);        // sin metraje el cálculo da cero…
        Assert.Equal(D("90"), linea.MontoFinal);       // …pero se cobra lo escrito
    }

    [Fact]
    public void Planificar_ImporteCero_DejaLaTiendaSinCobrar()
    {
        var ajustes = new Dictionary<int, decimal> { [1] = 0m };
        var plan = Arbitrios.Planificar([new(1, D("20"), true, false)], D("1.5"), ajustes);

        var linea = Assert.Single(plan);
        Assert.Equal(Arbitrios.Resultados.SinMonto, linea.Resultado);
        Assert.Equal(D("30"), linea.MontoCalculado);
    }

    [Fact]
    public void Planificar_ConContratoPeroSinMetraje_NoGeneraUnCargoEnCero()
    {
        var plan = Arbitrios.Planificar([new(1, 0m, true, false)], D("1.5"), null);

        Assert.Equal(Arbitrios.Resultados.SinMonto, Assert.Single(plan).Resultado);
    }

    [Fact]
    public void Planificar_RespetaElOrdenYCubreTodasLasTiendas()
    {
        var plan = Arbitrios.Planificar(
            [new(3, D("10"), true, false), new(1, D("10"), false, false), new(2, D("10"), true, true)],
            D("2"), null);

        Assert.Equal([3, 1, 2], plan.Select(l => l.TiendaId));
        Assert.Equal(
            [Arbitrios.Resultados.Generada, Arbitrios.Resultados.SinContrato, Arbitrios.Resultados.YaGenerada],
            plan.Select(l => l.Resultado));
    }
    [Fact]
    public void Planificar_Desmarcada_ConservaSuImportePeroNoSeCobra()
    {
        var excluidas = new HashSet<int> { 1 };
        var plan = Arbitrios.Planificar([new(1, D("20"), true, false)], D("1.5"), null, excluidas);

        var linea = Assert.Single(plan);
        Assert.Equal(Arbitrios.Resultados.Excluida, linea.Resultado);
        Assert.Equal(D("30"), linea.MontoFinal);       // el importe queda en el histórico
    }

    [Fact]
    public void Planificar_DesmarcarNoCambiaLoQueNoSePodiaCobrar()
    {
        var excluidas = new HashSet<int> { 1, 2 };
        var plan = Arbitrios.Planificar(
            [new(1, D("20"), false, false), new(2, D("20"), true, true)], D("1.5"), null, excluidas);

        Assert.Equal(
            new[] { Arbitrios.Resultados.SinContrato, Arbitrios.Resultados.YaGenerada },
            plan.Select(l => l.Resultado));
    }

    [Fact]
    public void Planificar_DesmarcadaYSinImporte_CuentaComoDesmarcada()
    {
        var excluidas = new HashSet<int> { 1 };
        var plan = Arbitrios.Planificar([new(1, 0m, true, false)], D("1.5"), null, excluidas);

        Assert.Equal(Arbitrios.Resultados.Excluida, Assert.Single(plan).Resultado);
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
