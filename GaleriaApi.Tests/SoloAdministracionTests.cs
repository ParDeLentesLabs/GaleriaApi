using System.Security.Claims;
using GaleriaApi.Api.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Xunit;

namespace GaleriaApi.Tests;

// Anular egresos y eliminar gastos: solo el administrador de la galería y el SuperAdmin (02/10/2026).
public sealed class SoloAdministracionTests
{
    [Theory]
    [InlineData("Cobranzas")]
    [InlineData("Contabilidad")]
    [InlineData("Lector")]
    public void OtrosRoles_RecibenProhibidoConMotivo(string rol)
    {
        var contexto = Contexto(new Claim(ClaimTypes.Role, rol));

        new SoloAdministracionAttribute().OnAuthorization(contexto);

        var resultado = Assert.IsType<ObjectResult>(contexto.Result);
        Assert.Equal(StatusCodes.Status403Forbidden, resultado.StatusCode);
        Assert.Contains("SOLO_ADMINISTRACION", System.Text.Json.JsonSerializer.Serialize(resultado.Value));
    }

    [Theory]
    [InlineData("AdminGaleria")]
    [InlineData("SuperAdmin")]
    public void Administracion_Pasa(string rol)
    {
        var contexto = Contexto(new Claim(ClaimTypes.Role, rol));

        new SoloAdministracionAttribute().OnAuthorization(contexto);

        Assert.Null(contexto.Result);
    }

    [Fact]
    public void SuperAdminPorMarca_PasaAunqueNoTengaElRol()
    {
        var contexto = Contexto(new Claim("is_superadmin", "true"), new Claim(ClaimTypes.Role, "Cobranzas"));

        new SoloAdministracionAttribute().OnAuthorization(contexto);

        Assert.Null(contexto.Result);
    }

    [Fact]
    public void SinSesion_LoResuelveLaAutenticacion()
    {
        var contexto = Contexto();

        new SoloAdministracionAttribute().OnAuthorization(contexto);

        Assert.Null(contexto.Result);
    }

    private static AuthorizationFilterContext Contexto(params Claim[] claims)
    {
        var identidad = claims.Length == 0 ? new ClaimsIdentity() : new ClaimsIdentity(claims, "prueba");
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(identidad) };
        return new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), []);
    }
}
