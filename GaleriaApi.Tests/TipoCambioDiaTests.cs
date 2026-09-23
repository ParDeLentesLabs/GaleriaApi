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
    public void Guarda_cuatro_decimales_y_convierte_al_centimo()
    {
        Assert.Equal(3.7855m, ReglasTipoCambioDia.Validar(3.78546m, Hoy, Hoy).Valor);
        // 450 dólares a 3.385: 1,523.25 exactos, sin arrastrar decimales.
        Assert.Equal(1523.25m, ReglasTipoCambioDia.ConvertirASoles(450m, 3.385m));
        Assert.Equal(0.38m, ReglasTipoCambioDia.ConvertirASoles(0.1m, 3.75m));
    }
}
