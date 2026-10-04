using GaleriaApi.Application.Services;
using GaleriaApi.Application.Utilities;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>El monto en letras de los recibos y del contrato (B-19 del CODIGO 123 y N-09 del 369).</summary>
public sealed class NumeroALetrasTests
{
    [Theory]
    [InlineData(10.995, "Once y 00/100 Soles")]          // antes: «Diez y 100/100»
    [InlineData(10.994, "Diez y 99/100 Soles")]
    [InlineData(22, "Veintidós y 00/100 Soles")]          // antes: «Veinte y Dos»
    [InlineData(1529.5, "Mil Quinientos Veintinueve y 50/100 Soles")]
    [InlineData(0.004, "Cero y 00/100 Soles")]
    public void ElReciboEnSoles(decimal monto, string esperado)
        => Assert.Equal(esperado, NumeroALetras.Convertir(monto, "S/"));

    [Fact]
    public void ElReciboEnDolares()
        => Assert.Equal("Treinta y Uno y 05/100 Dólares Americanos", NumeroALetras.Convertir(31.05m, "US$"));

    [Fact]
    public void ElContrato_RedondeaAlCentimoAntesDeSeparar()
    {
        Assert.Equal("Once y 00/100", ContratoHelper.MontoTexto(10.995m));
        Assert.Equal("Mil y 50/100", ContratoHelper.MontoTexto(1000.5m));
    }
}
