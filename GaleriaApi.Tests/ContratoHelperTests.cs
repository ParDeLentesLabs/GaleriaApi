using GaleriaApi.Application.Services;
using GaleriaApi.Domain.Interfaces.Repositories;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Textos del contrato: importes y años en letras y reemplazo de marcadores.
/// Un error aquí sale impreso en un documento que firma el cliente.
/// </summary>
public sealed class ContratoHelperTests
{
    private static ContratoData Datos(string moneda = "Soles") => new(
        PadronId: 1,
        Puesto: "02",
        Nombre: "Roger VERONICA QUISPE",
        Dni: "76178821",
        Ruc: null,
        Direccion: "Calle Sargento Enrique Villar 563",
        Metraje: 4.50m,
        PagoMensual: 150m,
        NumeroMeses: 3m,
        FechaInicio: new DateTime(2026, 4, 1),
        FechaFin: new DateTime(2026, 6, 30),
        Moneda: moneda,
        Upe: "19",
        PisoNombre: "La Victoria",
        ArrendadorNombre: "Yheason Steve NINA CHIPANA",
        ArrendadorRuc: "10404787972",
        ArrendadorDireccion: "Jr. Antonio Bazo Nº 1140");

    [Theory]
    [InlineData(22, "veintidós")]
    [InlineData(23, "veintitrés")]
    [InlineData(26, "veintiséis")]
    [InlineData(21, "veintiuno")]
    [InlineData(100, "cien")]
    [InlineData(150, "ciento cincuenta")]
    [InlineData(1000, "mil")]
    public void NumeroPalabras_EscribeConTilde(int numero, string esperado)
    {
        Assert.Equal(esperado, ContratoHelper.NumeroPalabras(numero));
    }

    [Fact]
    public void AnnoTexto_EscribeElAnioEnLetrasConMayusculas()
    {
        Assert.Equal("Dos Mil Veintiséis", ContratoHelper.AnnoTexto(2026));
    }

    [Fact]
    public void MontoTexto_IncluyeLosCentimos()
    {
        Assert.Equal("Ciento cincuenta y 00/100", ContratoHelper.MontoTexto(150m));
        Assert.Equal("Mil y 50/100", ContratoHelper.MontoTexto(1000.5m));
    }

    [Fact]
    public void Resolver_ReemplazaLosMarcadoresDelContrato()
    {
        var texto = ContratoHelper.Resolver(
            "{{ARRENDADOR_NOMBRE}} alquila a {{ARRENDATARIO_NOMBRE}} la tienda {{TIENDA_PUESTO}} " +
            "por {{MONEDA_SIMBOLO}} {{MONTO_NUM}} durante {{PLAZO_MESES_NUM}} ({{PLAZO_MESES_TEXTO}}) meses " +
            "desde el {{FECHA_INICIO_DIA}} de {{FECHA_INICIO_MES}} del {{FECHA_INICIO_ANNO_TEXTO}}.",
            Datos());

        Assert.Contains("Yheason Steve NINA CHIPANA", texto);
        Assert.Contains("Roger VERONICA QUISPE", texto);
        Assert.Contains("S/ 150.00", texto);
        Assert.Contains("03 (TRES) meses", texto);
        Assert.Contains("01 de Abril del Dos Mil Veintiséis", texto);
        Assert.DoesNotContain("{{", texto);
    }

    [Fact]
    public void Resolver_UsaElSimboloDeLaMonedaDelContrato()
    {
        Assert.Contains("USD$", ContratoHelper.Resolver("{{MONEDA_SIMBOLO}}", Datos("Dolares")));
        Assert.Contains("S/",   ContratoHelper.Resolver("{{MONEDA_SIMBOLO}}", Datos("Soles")));
    }

    [Fact]
    public void IdentificacionArrendatario_UsaRucSiLoTiene()
    {
        var conRuc = Datos() with { Ruc = "10761788211" };
        var (intro, firma) = ContratoHelper.IdentificacionArrendatario(conRuc);
        Assert.Equal("RUC. Nº 10761788211", intro);
        Assert.Equal(intro, firma);

        var (soloDni, _) = ContratoHelper.IdentificacionArrendatario(Datos());
        Assert.Equal("DNI Nº 76178821", soloDni);
    }
}
