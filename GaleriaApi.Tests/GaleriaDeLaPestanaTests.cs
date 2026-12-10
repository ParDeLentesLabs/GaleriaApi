using System.Security.Claims;
using GaleriaApi.Api.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>S-31: una pestaña que muestra otra galería que la del token no lee ni graba nada.</summary>
public sealed class GaleriaDeLaPestanaTests
{
    private static AuthorizationFilterContext Contexto(string ruta, string? cabecera, string? empresa = "3", string tipo = "access")
    {
        var http = new DefaultHttpContext();
        http.Request.Path = ruta;
        if (cabecera is not null) http.Request.Headers[GaleriaDeLaPestanaFilter.Cabecera] = cabecera;
        var claims = new List<Claim> { new("token_type", tipo), new("empresa_nombre", "Galeria Exportadores") };
        if (empresa is not null) claims.Add(new Claim("empresa_id", empresa));
        http.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"));
        return new AuthorizationFilterContext(
            new ActionContext(http, new RouteData(), new ActionDescriptor()), new List<IFilterMetadata>());
    }

    private static int? Estado(AuthorizationFilterContext c)
    {
        new GaleriaDeLaPestanaFilter().OnAuthorization(c);
        return (c.Result as ObjectResult)?.StatusCode;
    }

    [Theory]
    [InlineData("3", "3", false)]
    [InlineData("1", "3", true)]
    [InlineData(" 1 ", "3", true)]
    [InlineData(null, "3", false)]
    [InlineData("", "3", false)]
    [InlineData("abc", "3", false)]
    [InlineData("1", null, false)]
    public void HayConflicto_SoloSiLaPestanaDiceOtraGaleria(string? pestana, string? token, bool esperado)
        => Assert.Equal(esperado, GaleriaDeLaPestanaFilter.HayConflicto(pestana, token));

    [Fact]
    public void LaPestanaConOtraGaleria_Recibe409ConElCodigoYLaGaleriaVigente()
    {
        var c = Contexto("/api/egreso-caja", "1");

        Assert.Equal(409, Estado(c));
        var cuerpo = ((ObjectResult)c.Result!).Value!;
        Assert.Equal(GaleriaDeLaPestanaFilter.Codigo, cuerpo.GetType().GetProperty("codigo")!.GetValue(cuerpo));
        Assert.Equal(3, cuerpo.GetType().GetProperty("galeriaId")!.GetValue(cuerpo));
        Assert.Contains("«Galeria Exportadores»", (string)cuerpo.GetType().GetProperty("message")!.GetValue(cuerpo)!);
    }

    [Fact]
    public void LaMismaGaleria_SinCabecera_LasRutasDeIngresoYElTokenDeIngreso_Pasan()
    {
        Assert.Null(Estado(Contexto("/api/egreso-caja", "3")));
        Assert.Null(Estado(Contexto("/api/egreso-caja", null)));
        Assert.Null(Estado(Contexto("/api/auth/confirmar-empresa", "1")));
        Assert.Null(Estado(Contexto("/api/egreso-caja", "1", tipo: "pre_auth")));
    }
}
