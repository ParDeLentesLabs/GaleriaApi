using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// La moneda llega escrita de muchas formas segun por donde entro el dato. Cada
/// caso de aqui salio de la base: el padron guarda "Dolares" o "Dólares", FoxPro
/// dejo "ME" y "MN", y las pantallas mandan "DOLARES".
/// </summary>
public class MonedasTests
{
    [Theory]
    [InlineData("DOLARES")]
    [InlineData("Dolares")]
    [InlineData("Dólares")]      // lo que graba la pantalla de contratos
    [InlineData("DÓLARES")]
    [InlineData("dólares")]
    [InlineData("Dolar")]
    [InlineData("USD")]
    [InlineData("US$")]
    [InlineData("$")]
    [InlineData("ME")]           // FoxPro: moneda extranjera
    [InlineData("  Dólares  ")]
    public void Normalizar_CualquierVarianteDeDolares_DevuelveDOLARES(string entrada)
    {
        Assert.Equal("DOLARES", Monedas.Normalizar(entrada));
        Assert.True(Monedas.EsDolares(entrada));
    }

    [Theory]
    [InlineData("SOLES")]
    [InlineData("Soles")]
    [InlineData("soles")]
    [InlineData("MN")]           // FoxPro: moneda nacional
    [InlineData("S/")]
    [InlineData("PEN")]
    public void Normalizar_CualquierVarianteDeSoles_DevuelveSOLES(string entrada)
    {
        Assert.Equal("SOLES", Monedas.Normalizar(entrada));
        Assert.False(Monedas.EsDolares(entrada));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Normalizar_SinValor_AsumeSoles(string? entrada)
    {
        // Es la moneda del sistema: ante la duda no se factura en dolares.
        Assert.Equal("SOLES", Monedas.Normalizar(entrada));
    }

    [Fact]
    public void Normalizar_TextoDesconocido_AsumeSoles()
    {
        Assert.Equal("SOLES", Monedas.Normalizar("EUROS"));
        Assert.Equal("SOLES", Monedas.Normalizar("cualquier cosa"));
    }

    [Fact]
    public void Normalizar_ElResultadoNoCambiaSiSeVuelveANormalizar()
    {
        foreach (var entrada in new[] { "Dólares", "MN", "US$", "soles" })
        {
            var una = Monedas.Normalizar(entrada);
            Assert.Equal(una, Monedas.Normalizar(una));
        }
    }
}
