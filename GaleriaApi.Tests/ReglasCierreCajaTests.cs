using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>Cierre de caja (revisión funcional del 07/12/2026): manual o automático a las 00:00 de Lima.</summary>
public sealed class ReglasCierreCajaTests
{
    private static readonly DateTime Hoy = new(2026, 12, 7);

    [Fact]
    public void Hoy_sin_cierre_esta_abierta()
        => Assert.False(ReglasCierreCaja.EstaCerrada(Hoy, Hoy, cerradaAMano: false));

    [Fact]
    public void Hoy_cerrada_a_mano_esta_cerrada()
        => Assert.True(ReglasCierreCaja.EstaCerrada(Hoy.AddHours(15), Hoy, cerradaAMano: true));

    [Fact]
    public void Un_dia_pasado_esta_cerrado_aunque_nadie_lo_haya_cerrado()
        => Assert.True(ReglasCierreCaja.EstaCerrada(Hoy.AddDays(-1), Hoy, cerradaAMano: false));

    [Fact]
    public void Dia_abierto_no_tiene_impedimento_para_nadie()
        => Assert.Null(ReglasCierreCaja.Impedimento(Hoy, Hoy, false, esAdministrador: false, motivo: null, "cobrar"));

    [Fact]
    public void Dia_cerrado_sin_administracion_se_rechaza()
    {
        var imp = ReglasCierreCaja.Impedimento(Hoy.AddDays(-2), Hoy, false, esAdministrador: false, motivo: "lo que sea", "cobrar");
        Assert.NotNull(imp);
        Assert.Equal(ReglasCierreCaja.Codigos.SinPermiso, imp!.Value.Codigo);
        Assert.Contains("05/12/2026", imp.Value.Mensaje);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Dia_cerrado_con_administracion_pide_motivo(string? motivo)
    {
        var imp = ReglasCierreCaja.Impedimento(Hoy, Hoy, cerradaAMano: true, esAdministrador: true, motivo, "anular un recibo");
        Assert.NotNull(imp);
        Assert.Equal(ReglasCierreCaja.Codigos.FaltaMotivo, imp!.Value.Codigo);
        Assert.Contains("de hoy", imp.Value.Mensaje);
    }

    [Fact]
    public void Dia_cerrado_con_administracion_y_motivo_se_permite()
        => Assert.Null(ReglasCierreCaja.Impedimento(Hoy.AddDays(-1), Hoy, false, esAdministrador: true, "cobro olvidado", "cobrar"));

    [Fact]
    public void El_motivo_se_limpia_y_tiene_tope()
    {
        Assert.Null(ReglasCierreCaja.NormalizarMotivo("  "));
        Assert.Equal("cobro olvidado", ReglasCierreCaja.NormalizarMotivo("  cobro olvidado "));
        Assert.Throws<ArgumentException>(() => ReglasCierreCaja.NormalizarMotivo(new string('x', ReglasCierreCaja.MotivoMaximo + 1)));
    }
}
