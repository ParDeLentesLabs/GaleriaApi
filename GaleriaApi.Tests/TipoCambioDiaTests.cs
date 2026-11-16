using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// El tipo de cambio del día lo escribe la oficina, así que las reglas están para atajar el
/// dedazo (3.9 tecleado como 39) y el valor de un día que todavía no llegó.
/// </summary>
public class TipoCambioDiaTests
{
    private static readonly DateTime Hoy = new(2026, 9, 22);

    [Theory]
    [InlineData("3.785")]
    [InlineData("0.5")]
    [InlineData("20")]
    public void Acepta_un_tipo_de_cambio_razonable(string valor)
    {
        var (ok, error, guardado) = ReglasTipoCambioDia.Validar(decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture), Hoy, Hoy);
        Assert.True(ok);
        Assert.Null(error);
        Assert.Equal(decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture), guardado);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3.5")]
    [InlineData("0.4")]
    [InlineData("39")]
    public void Rechaza_cero_negativos_y_el_dedazo(string valor)
    {
        var (ok, error, _) = ReglasTipoCambioDia.Validar(decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture), Hoy, Hoy);
        Assert.False(ok);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void No_se_carga_el_de_un_dia_que_no_llego()
    {
        var (ok, error, _) = ReglasTipoCambioDia.Validar(3.8m, Hoy.AddDays(1), Hoy);
        Assert.False(ok);
        Assert.Contains("todavía no llegó", error);

        // El de ayer sí: a veces se carga al día siguiente.
        Assert.True(ReglasTipoCambioDia.Validar(3.8m, Hoy.AddDays(-1), Hoy).Valido);
    }

    [Fact]
    public void Corrige_quien_tiene_el_modulo_Tipo_de_Cambio_y_el_superadmin()
    {
        Assert.True(ReglasTipoCambioDia.PuedeCorregir(false, new HashSet<int> { 19, 31 }));
        Assert.True(ReglasTipoCambioDia.PuedeCorregir(true, new HashSet<int>()));
        // Cobranzas cobra y registra egresos, pero no tiene Tipo de Cambio.
        Assert.False(ReglasTipoCambioDia.PuedeCorregir(false, new HashSet<int> { 30, 31 }));
    }

    [Fact]
    public void Sin_permiso_para_corregir_solo_se_carga_el_de_hoy()
    {
        Assert.Null(ReglasTipoCambioDia.MotivoParaNoCargar(false, Hoy, Hoy));
        Assert.Contains("de hoy", ReglasTipoCambioDia.MotivoParaNoCargar(false, Hoy.AddDays(-1), Hoy));
        // Con el módulo, el de ayer sí (a veces se carga al día siguiente).
        Assert.Null(ReglasTipoCambioDia.MotivoParaNoCargar(true, Hoy.AddDays(-1), Hoy));
    }

    [Fact]
    public void Un_egreso_conserva_su_tipo_de_cambio_si_no_cambia_de_dia_ni_de_moneda()
    {
        // Corregir el concepto de un egreso en dólares no le cambia la conversión.
        Assert.True(ReglasTipoCambioDia.EgresoConservaTipoCambio(false, "DOLARES", Hoy, "Dólares", Hoy));

        // Nuevo, otro día o recién pasado a dólares: toma el vigente de su fecha.
        Assert.False(ReglasTipoCambioDia.EgresoConservaTipoCambio(true, null, null, "DOLARES", Hoy));
        Assert.False(ReglasTipoCambioDia.EgresoConservaTipoCambio(false, "DOLARES", Hoy.AddDays(-1), "DOLARES", Hoy));
        Assert.False(ReglasTipoCambioDia.EgresoConservaTipoCambio(false, "SOLES", Hoy, "DOLARES", Hoy));

        // En soles no lleva tipo de cambio.
        Assert.False(ReglasTipoCambioDia.EgresoConservaTipoCambio(false, "DOLARES", Hoy, "SOLES", Hoy));
    }

    [Fact]
    public void Guarda_cuatro_decimales_y_convierte_al_centimo()
    {
        Assert.Equal(3.7855m, ReglasTipoCambioDia.Validar(3.78546m, Hoy, Hoy).Valor);
        // 450 dólares a 3.385: 1,523.25 exactos, sin arrastrar decimales.
        Assert.Equal(1523.25m, ReglasTipoCambioDia.ConvertirASoles(450m, 3.385m));
        Assert.Equal(0.38m, ReglasTipoCambioDia.ConvertirASoles(0.1m, 3.75m));
    }

    // ── soles de un cobro en dólares (B-06 del CODIGO 123) ─────────────────────────

    [Theory]
    [InlineData(10, 3.45, 34.50)]     // justo
    [InlineData(28.99, 3.45, 100.00)] // se escribieron S/ 100 y la pantalla calculó US$ 28,99 (= S/ 100,02)
    [InlineData(450, 3.385, 1523.25)]
    public void Los_soles_que_salen_del_tipo_de_cambio_se_aceptan(decimal dolares, decimal tipoCambio, decimal soles)
        => Assert.Null(ReglasTipoCambioDia.MotivoSolesQueNoCorresponden(dolares, tipoCambio, soles));

    [Theory]
    [InlineData(10, 3.45, 35.50)]  // lo que grabó el 3.er QA: el equivalente que mandó la pantalla
    [InlineData(10, 3.45, 1.00)]   // el del 1.er QA
    public void Los_soles_que_no_salen_del_tipo_de_cambio_se_rechazan(decimal dolares, decimal tipoCambio, decimal soles)
    {
        var motivo = ReglasTipoCambioDia.MotivoSolesQueNoCorresponden(dolares, tipoCambio, soles);

        Assert.NotNull(motivo);
        Assert.Contains("34", motivo);
    }
}
