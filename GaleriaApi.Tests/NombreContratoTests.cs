using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// El nombre de un contrato es el de quien alquila (<c>dbo.Padron.Nombre</c> no acepta nulos), no el nombre del local: si no
/// se escribe, sale del inquilino elegido; sin nombre y sin inquilino se pide uno de los dos.
/// </summary>
public sealed class NombreContratoTests
{
    [Fact]
    public void Resolver_ConNombreEscrito_LoDejaTalCualSinEspacios()
    {
        Assert.Equal("TEXTILES DEL SUR", NombreContrato.Resolver("  TEXTILES DEL SUR ", "Adauto Elescano David"));
        Assert.Equal("TEXTILES DEL SUR", NombreContrato.Resolver("TEXTILES DEL SUR", null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Resolver_SinNombreEscritoYConInquilino_TomaElDelInquilino(string? nombre)
    {
        Assert.Equal("Adauto Elescano David", NombreContrato.Resolver(nombre, "  Adauto Elescano David "));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("  ", "  ")]
    public void Resolver_SinNombreNiInquilino_PideUnoDeLosDos(string? nombre, string? nombreInquilino)
    {
        var error = Assert.Throws<ArgumentException>(() => NombreContrato.Resolver(nombre, nombreInquilino));

        Assert.Contains("inquilino", error.Message);
    }

    [Fact]
    public void Resolver_ConUnNombreDeInquilinoLargo_NoPasaDelLargoDeLaColumna()
    {
        var nombre = NombreContrato.Resolver(null, new string('A', 250));

        Assert.Equal(NombreContrato.Largo, nombre.Length);
    }
}
