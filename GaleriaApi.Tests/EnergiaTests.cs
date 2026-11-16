using System.Globalization;
using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Reglas del consumo de energía eléctrica: diferencia de lecturas por el factor, redondeado hacia
/// arriba a soles enteros como el sistema anterior, y qué tiendas generan deuda. Los importes van como
/// texto para no arrastrar errores de double.
/// </summary>
public class EnergiaTests
{
    private static decimal D(string valor) => decimal.Parse(valor, CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("2215", "2376", "1", "161")]      // la fila de ejemplo de la pantalla FoxPro
    [InlineData("80", "197", "0.85", "100")]      // 99.45: hacia arriba, no al más cercano
    [InlineData("150", "250", "0.85", "85")]      // 85.00 exacto no sube
    [InlineData("0", "10.01", "1", "11")]
    [InlineData("560", "500", "1", "0")]          // lectura menor: sin consumo
    [InlineData("500", "0", "1", "0")]            // L. Actual ya convertida en L. Anterior
    [InlineData("100", "200", "0", "0")]          // sin factor tampoco
    public void CalcularConsumo_Redondeado_EsDiferenciaPorFactorHaciaArriba(
        string anterior, string actual, string factor, string esperado)
    {
        Assert.Equal(D(esperado), Energia.CalcularConsumo(D(anterior), D(actual), D(factor), redondear: true));
    }

    [Theory]
    [InlineData("80", "197", "0.85", "99.45")]
    [InlineData("0", "1", "1.005", "1.01")]       // 1.005: redondeo comercial, no bancario
    [InlineData("10", "10", "1", "0")]
    public void CalcularConsumo_SinRedondear_EsACentimos(string anterior, string actual, string factor, string esperado)
    {
        Assert.Equal(D(esperado), Energia.CalcularConsumo(D(anterior), D(actual), D(factor), redondear: false));
    }

    [Fact]
    public void Diferencia_PuedeSerNegativa_ParaQueLaPantallaAvise()
    {
        Assert.Equal(D("-60"), Energia.Diferencia(D("560"), D("500")));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1000.5")]
    [InlineData("1.12345")]
    public void ValidarFactor_Rechaza_CeroNegativoExcesivoOConMasDeCuatroDecimales(string factor)
    {
        Assert.Throws<ArgumentException>(() => Energia.ValidarFactor(D(factor)));
    }

    [Fact]
    public void ValidarFactor_Acepta_HastaCuatroDecimales()
    {
        Energia.ValidarFactor(D("1.1234"));
        Energia.ValidarFactor(D("1000"));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("1.234")]
    [InlineData("100000000")]
    public void ValidarLectura_Rechaza_NegativaConTresDecimalesOMayorQueLaColumna(string lectura)
    {
        var ex = Assert.Throws<ArgumentException>(() => Energia.ValidarLectura(D(lectura), Energia.Campos.Actual));
        Assert.Contains("L. Actual", ex.Message);
    }

    [Fact]
    public void ValidarLectura_Acepta_CeroYElMaximoDeLaColumna()
    {
        Energia.ValidarLectura(0m, Energia.Campos.Anterior);
        Energia.ValidarLectura(Energia.LecturaMaxima, Energia.Campos.Manual);
    }

    [Theory]
    [InlineData("anterior", true)]
    [InlineData("actual", true)]
    [InlineData("manual", true)]
    [InlineData("consumo", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Campos_SoloLasTresLecturasDeLaGrilla(string? campo, bool valido)
    {
        Assert.Equal(valido, Energia.Campos.EsValido(campo));
    }

    [Fact]
    public void PlanificarDeuda_SoloMarcadasConConsumoNoLibresYSinDeudaDelMes()
    {
        var filas = new[]
        {
            new EnergiaPlanEntrada(1, D("2215"), D("2376"), Libre: false, YaGenerada: false),
            new EnergiaPlanEntrada(2, D("100"), D("150"), Libre: false, YaGenerada: false),
            new EnergiaPlanEntrada(3, D("100"), D("150"), Libre: true, YaGenerada: false),
            new EnergiaPlanEntrada(4, D("100"), D("150"), Libre: false, YaGenerada: true),
            new EnergiaPlanEntrada(5, D("500"), D("0"), Libre: false, YaGenerada: false),
        };

        var plan = Energia.PlanificarDeuda(filas, D("1.1"), redondear: true, excluidas: new HashSet<int> { 2, 4 });

        Assert.Equal(
            [Energia.Resultados.Generar, Energia.Resultados.Desmarcada, Energia.Resultados.Libre,
             Energia.Resultados.YaGenerada, Energia.Resultados.SinConsumo],
            plan.Select(p => p.Resultado));
        Assert.Equal(D("178"), plan[0].Consumo); // 161 × 1.1 = 177.1 → 178
    }
}
