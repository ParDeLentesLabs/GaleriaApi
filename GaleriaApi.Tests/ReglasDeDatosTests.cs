using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>Mes, año, fecha, monto y lectura de lo que se graba (B-07 del CODIGO 123).</summary>
public sealed class ReglasDeDatosTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(12)]
    public void UnMesDel1Al12_Vale(int mes) => Assert.Null(ReglasDeDatos.MotivoMes(mes));

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(13)]
    public void UnMesFueraDeRango_NoVale(int mes) => Assert.NotNull(ReglasDeDatos.MotivoMes(mes));

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1899)]
    [InlineData(2101)]
    public void UnAnnoFueraDe1900A2100_NoVale(int anno) => Assert.NotNull(ReglasDeDatos.MotivoAnno(anno));

    [Fact]
    public void LaFecha_NombraElCampoYElRango()
    {
        Assert.Null(ReglasDeDatos.MotivoFecha(new DateTime(2026, 10, 3), "la fecha del egreso"));
        var motivo = ReglasDeDatos.MotivoFecha(new DateTime(1, 1, 1), "la fecha del egreso");
        Assert.NotNull(motivo);
        Assert.StartsWith("La fecha del egreso", motivo);
        Assert.Contains("1900", motivo);
    }

    [Theory]
    [InlineData(0.001)]   // se guardaba como 0,00
    [InlineData(0)]
    [InlineData(-1)]
    public void UnMontoQueAlCentimoNoLlegaACero_NoVale(decimal monto) => Assert.NotNull(ReglasDeDatos.MotivoMonto(monto));

    [Theory]
    [InlineData(0.005)]   // redondea a 0,01
    [InlineData(10.5)]
    public void UnMontoDeAlMenosUnCentimo_Vale(decimal monto) => Assert.Null(ReglasDeDatos.MotivoMonto(monto));

    [Fact]
    public void UnaLecturaNegativa_NoVale_YCeroSi()
    {
        Assert.NotNull(ReglasDeDatos.MotivoLectura(-1));
        Assert.Null(ReglasDeDatos.MotivoLectura(0));
    }

    [Fact]
    public void Exigir_LanzaElPrimerMotivo()
    {
        var ex = Assert.Throws<ArgumentException>(() => ReglasDeDatos.Exigir(null, "primero", "segundo"));
        Assert.Equal("primero", ex.Message);
        ReglasDeDatos.Exigir(null, null);
    }
}
