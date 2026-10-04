using GaleriaApi.Api.Errores;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Los errores de SQL que son datos fuera de medida responden 400 (o 409 si es un repetido) con un mensaje claro, sin
/// nombrar la base ni la tabla (B-04 del CODIGO 123). Lo demás sigue siendo un 500.
/// </summary>
public sealed class ErrorDeDatosTests
{
    [Fact]
    public void TextoMasLargoQueSuColumna_NombraLaColumnaYNoLaTabla()
    {
        var r = ErrorDeDatos.Traducir(2628,
            "String or binary data would be truncated in table 'Galeria123.dbo.Movimiento', column 'Obs'. Truncated value: 'AAAA'.");

        Assert.NotNull(r);
        Assert.Equal(StatusCodes.Status400BadRequest, r.Value.Estado);
        Assert.Contains("«Obs»", r.Value.Mensaje);
        Assert.DoesNotContain("Movimiento", r.Value.Mensaje);
        Assert.DoesNotContain("Galeria123", r.Value.Mensaje);
    }

    [Theory]
    [InlineData(8152, 400)]
    [InlineData(8115, 400)]
    [InlineData(220, 400)]
    [InlineData(232, 400)]
    [InlineData(517, 400)]
    [InlineData(242, 400)]
    [InlineData(2627, 409)]
    [InlineData(2601, 409)]
    public void ErroresDeDatos_SeResponden4xx(int numero, int estado)
        => Assert.Equal(estado, ErrorDeDatos.Traducir(numero, "x")?.Estado);

    [Theory]
    [InlineData(102)]    // sintaxis: es un error del servidor
    [InlineData(1205)]   // interbloqueo
    [InlineData(547)]    // clave foránea
    [InlineData(8134)]   // división por cero
    public void LosDemasErrores_SiguenSiendo500(int numero)
        => Assert.Null(ErrorDeDatos.Traducir(numero, "x"));

    [Fact]
    public void SoloLasValidacionesDelSistema_SeRespondenComo400()
    {
        // F-15: una ArgumentException del propio código es una validación; una de .NET (aquí Enum.Parse) no.
        Assert.True(ErrorDeDatos.EsValidacionDelSistema(Lanzar(() => throw new ArgumentException("motivo"))));
        Assert.False(ErrorDeDatos.EsValidacionDelSistema(Lanzar(() => Enum.Parse(typeof(DayOfWeek), "QA123"))));
        Assert.False(ErrorDeDatos.EsValidacionDelSistema(Lanzar(() => throw new ArgumentNullException("x"))));
    }

    private static Exception Lanzar(Action accion)
    {
        try
        {
            accion();
        }
        catch (Exception ex)
        {
            return ex;
        }

        throw new InvalidOperationException("No lanzó.");
    }
}
