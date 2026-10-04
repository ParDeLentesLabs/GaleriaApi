using GaleriaApi.Api.Errores;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>Los errores de validación del modelo salen en español y con el campo, sin nombres internos (I-02 del CODIGO 123).</summary>
public sealed class ErroresDeModeloTests
{
    private static IReadOnlyList<string> Mensajes(params (string Clave, string Mensaje)[] errores)
    {
        var estado = new ModelStateDictionary();
        foreach (var (clave, mensaje) in errores)
        {
            estado.AddModelError(clave, mensaje);
        }

        return ErroresDeModelo.Mensajes(estado);
    }

    [Fact]
    public void UnValorQueNoSePuedeLeer_DiceElCampoYNoElTipoInterno()
    {
        var m = Mensajes(
            ("dto", "The dto field is required."),
            ("$.fInicio", "The JSON value could not be converted to System.Nullable`1[System.DateTime]. Path: $.fInicio"));

        var unico = Assert.Single(m);
        Assert.Equal("«fInicio» no tiene un formato válido", unico);
        Assert.DoesNotContain("System", unico);
    }

    [Fact]
    public void UnTextoLargo_DiceElMaximo()
        => Assert.Equal("«Dni» no puede tener más de 20 caracteres",
            Assert.Single(Mensajes(("Dni", "The field Dni must be a string or array type with a maximum length of '20'."))));

    [Fact]
    public void SinCuerpo_LoDice()
        => Assert.Equal(ErroresDeModelo.SinCuerpo, Assert.Single(Mensajes(("dto", "The dto field is required."))));

    [Fact]
    public void UnCampoObligatorio_LoNombra()
        => Assert.Equal("Falta «Nombre»", Assert.Single(Mensajes(("Nombre", "The Nombre field is required."))));

    [Fact]
    public void UnParametroDeLaDireccionQueFalta_LoNombraYNoDiceQueFaltaElCuerpo()
    {
        // I-08: «?tienda=» obligatorio que no vino.
        var estado = new ModelStateDictionary();
        estado.AddModelError("tienda", "The tienda field is required.");
        var cuerpo = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "dto" };

        Assert.Equal("Falta «tienda»", Assert.Single(ErroresDeModelo.Mensajes(estado, cuerpo)));
    }
}
