using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// El contrato manda. De esta regla dependen la deuda que aparece al renovar, lo que se
/// acepta al generar cuotas a mano y el total que se imprime en el recibo del cliente:
/// si el plazo dice 3 meses a 600, el recibo tiene que decir 1,800 y no otra cosa.
/// </summary>
public sealed class CuotasDelContratoTests
{
    [Fact]
    public void Construir_UnaCuotaPorCadaMesDelPlazo()
    {
        var cuotas = CuotasDelContrato.Construir(new DateTime(2026, 9, 4), 3, 600m);

        Assert.Equal(3, cuotas.Count);
        Assert.Equal((9, 2026), (cuotas[0].Mes, cuotas[0].Anno));
        Assert.Equal((10, 2026), (cuotas[1].Mes, cuotas[1].Anno));
        Assert.Equal((11, 2026), (cuotas[2].Mes, cuotas[2].Anno));
        Assert.All(cuotas, c => Assert.Equal(600m, c.Importe));
    }

    [Fact]
    public void Construir_ElPeriodoDeCadaCuotaEmpalmaConElSiguiente()
    {
        var cuotas = CuotasDelContrato.Construir(new DateTime(2026, 9, 4), 3, 600m);

        Assert.Equal(new DateTime(2026, 9, 4), cuotas[0].Desde);
        Assert.Equal(new DateTime(2026, 10, 4), cuotas[0].Hasta);
        Assert.Equal(cuotas[0].Hasta, cuotas[1].Desde);
        Assert.Equal(cuotas[1].Hasta, cuotas[2].Desde);
    }

    [Fact]
    public void Construir_UnaAmpliacionDeSeisMesesGeneraSeisCuotas()
    {
        // Renovar un contrato que termina el 04/12/2026 por 6 meses mas.
        var cuotas = CuotasDelContrato.Construir(new DateTime(2026, 12, 4), 6, 800m);

        Assert.Equal(6, cuotas.Count);
        Assert.Equal((12, 2026), (cuotas[0].Mes, cuotas[0].Anno));
        Assert.Equal((5, 2027), (cuotas[5].Mes, cuotas[5].Anno));
        Assert.Equal(4800m, CuotasDelContrato.Total(6, 800m));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Construir_SinPlazoNoGeneraNada(int meses)
    {
        Assert.Empty(CuotasDelContrato.Construir(new DateTime(2026, 9, 4), meses, 600m));
    }

    [Fact]
    public void Construir_SinPagoMensualNoGeneraNada()
    {
        Assert.Empty(CuotasDelContrato.Construir(new DateTime(2026, 9, 4), 3, 0m));
    }

    [Fact]
    public void Total_EsElPlazoPorElPagoMensual()
    {
        Assert.Equal(1800m, CuotasDelContrato.Total(3, 600m));
        Assert.Equal(0m, CuotasDelContrato.Total(0, 600m));
        Assert.Equal(0m, CuotasDelContrato.Total(3, 0m));
    }

    // Contrato del 04/09/2026 al 04/12/2026.
    private static readonly DateTime Inicio = new(2026, 9, 4);
    private static readonly DateTime Fin = new(2026, 12, 4);

    [Theory]
    [InlineData(9, 2026)]   // el mes de inicio cuenta aunque arranque el dia 4
    [InlineData(10, 2026)]
    [InlineData(11, 2026)]
    [InlineData(12, 2026)]  // el mes de fin cuenta aunque termine el dia 4
    public void CubreElMes_AceptaLosMesesDelPlazo(int mes, int anno)
    {
        Assert.True(CuotasDelContrato.CubreElMes(Inicio, Fin, mes, anno));
    }

    [Theory]
    [InlineData(8, 2026)]   // anterior al contrato
    [InlineData(1, 2027)]   // el caso que descuadraba el recibo
    [InlineData(2, 2027)]
    [InlineData(3, 2027)]
    public void CubreElMes_RechazaLosMesesFueraDelPlazo(int mes, int anno)
    {
        Assert.False(CuotasDelContrato.CubreElMes(Inicio, Fin, mes, anno));
    }

    [Theory]
    [InlineData(0, 2026)]
    [InlineData(13, 2026)]
    [InlineData(9, 0)]
    public void CubreElMes_RechazaPeriodosInvalidos(int mes, int anno)
    {
        Assert.False(CuotasDelContrato.CubreElMes(Inicio, Fin, mes, anno));
    }

    [Fact]
    public void CubreElMes_TrasRenovarAceptaLosMesesNuevos()
    {
        var inicioRenovado = new DateTime(2026, 12, 4);
        var finRenovado = inicioRenovado.AddMonths(6);

        Assert.True(CuotasDelContrato.CubreElMes(inicioRenovado, finRenovado, 1, 2027));
        Assert.True(CuotasDelContrato.CubreElMes(inicioRenovado, finRenovado, 6, 2027));
        Assert.False(CuotasDelContrato.CubreElMes(inicioRenovado, finRenovado, 7, 2027));
    }
}
