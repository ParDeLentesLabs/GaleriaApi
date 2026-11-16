using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Fecha del recibo y cobros mayores que la deuda, como los resolvía FoxPro en Cobranzas.
/// Los servidores corren en UTC: desde las 19:00 de Lima ya es «mañana» para ellos.
/// </summary>
public class ReglasCobroTests
{
    private static readonly DateTime Hoy = new(2026, 9, 17);

    [Fact]
    public void HoraPeru_ALas2330DeLima_SigueSiendoElMismoDia()
    {
        // 23:30 de Lima del 17/09 = 04:30 UTC del 18/09.
        var utc = new DateTime(2026, 9, 18, 4, 30, 0, DateTimeKind.Utc);

        Assert.Equal(new DateTime(2026, 9, 17), HoraPeru.Hoy(utc));
        Assert.Equal(new DateTime(2026, 9, 17, 23, 30, 0), HoraPeru.Ahora(utc));
    }

    [Fact]
    public void HoraPeru_AlMediodia_NoCambiaLaFecha()
    {
        var utc = new DateTime(2026, 9, 17, 17, 0, 0, DateTimeKind.Utc);

        Assert.Equal(new DateTime(2026, 9, 17), HoraPeru.Hoy(utc));
    }

    [Fact]
    public void ResolverFecha_SinFecha_EsHoy()
    {
        Assert.Equal(Hoy, ReglasCobro.ResolverFecha(null, Hoy, puedeElegir: false));
    }

    [Fact]
    public void ResolverFecha_HoyConHora_SeQuedaConElDia()
    {
        var pedida = new DateTime(2026, 9, 17, 10, 45, 0);

        Assert.Equal(Hoy, ReglasCobro.ResolverFecha(pedida, Hoy, puedeElegir: false));
    }

    [Fact]
    public void ResolverFecha_OtroDia_ElCajeroNoPuede()
    {
        var ex = Assert.Throws<ArgumentException>(
            () => ReglasCobro.ResolverFecha(new DateTime(2026, 9, 15), Hoy, puedeElegir: false));

        Assert.Contains("administrador", ex.Message);
    }

    [Fact]
    public void ResolverFecha_OtroDia_ElAdministradorSi()
    {
        var fecha = ReglasCobro.ResolverFecha(new DateTime(2026, 9, 15), Hoy, puedeElegir: true);

        Assert.Equal(new DateTime(2026, 9, 15), fecha);
    }

    [Fact]
    public void ResolverFecha_Futura_NadiePuede()
    {
        Assert.Throws<ArgumentException>(
            () => ReglasCobro.ResolverFecha(new DateTime(2026, 9, 18), Hoy, puedeElegir: true));
    }

    [Theory]
    [InlineData(100, 100)]
    [InlineData(50, 100)]
    [InlineData(100.004, 100)]   // dentro de la tolerancia de medio céntimo
    public void EvaluarExceso_MontoDentroDeLaDeuda_NoMarca(decimal monto, decimal deuda)
    {
        Assert.Null(ReglasCobro.EvaluarExceso(monto, deuda, aceptarSinSaldo: false, "S/"));
    }

    [Fact]
    public void EvaluarExceso_MasQueElSaldo_SeRechazaAunqueSeAcepte()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => ReglasCobro.EvaluarExceso(150, 100, aceptarSinSaldo: true, "$"));

        Assert.Contains("mayor que el saldo", ex.Message);
    }

    [Fact]
    public void EvaluarExceso_SinSaldoYSinMarcar_SeRechaza()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => ReglasCobro.EvaluarExceso(100, 0, aceptarSinSaldo: false, "S/"));

        Assert.Contains("adelanto", ex.Message);
    }

    [Fact]
    public void EvaluarExceso_SinSaldoYMarcado_EsUnAdelantoNeg()
    {
        Assert.Equal("Neg", ReglasCobro.EvaluarExceso(100, 0, aceptarSinSaldo: true, "S/"));
    }

    [Theory]
    [InlineData("101", 52766)]
    [InlineData("101", 0)]
    public void MotivoSinContrato_ConContrato_NoRechaza(string tienda, int reg)
    {
        Assert.Null(ReglasCobro.MotivoSinContrato(hayContrato: true, tienda, reg));
    }

    [Fact]
    public void MotivoSinContrato_ConRegQueNoCorresponde_NombraLaTiendaYElReg()
    {
        // B-56: tienda que no existe, Reg de otra tienda, Reg inexistente o contrato anulado llegan aquí con «no hay contrato».
        var motivo = ReglasCobro.MotivoSinContrato(hayContrato: false, "ZZZ999", 1);

        Assert.NotNull(motivo);
        Assert.Contains("ZZZ999", motivo);
        Assert.Contains("Reg 1", motivo);
        Assert.Contains("contrato activo", motivo);
    }

    [Fact]
    public void MotivoSinContrato_SinRegYSinContratoEnLaTienda_NombraLaTienda()
    {
        var motivo = ReglasCobro.MotivoSinContrato(hayContrato: false, "ZZZ998", 0);

        Assert.NotNull(motivo);
        Assert.Contains("ZZZ998", motivo);
        Assert.DoesNotContain("Reg", motivo);
    }
}
