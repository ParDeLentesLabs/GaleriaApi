using System.Reflection;
using System.Security.Claims;
using GaleriaApi.Api.Controllers;
using GaleriaApi.Api.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// La matriz de módulos en la API: la lectura libre de un controlador no abre una acción que pide su propio módulo
/// (F-11) y Cobranzas baja los contratos que registra (B-23).
/// </summary>
public sealed class ModuloLecturaLibreTests
{
    private static async Task<IActionResult?> Autorizar(Type controlador, string accion, string metodo, string modulos)
    {
        var identidad = new ClaimsIdentity(new[] { new Claim("modulos", modulos) }, "prueba");
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(identidad) };
        http.Request.Method = metodo;
        var descriptor = new ControllerActionDescriptor
        {
            ControllerTypeInfo = controlador.GetTypeInfo(),
            MethodInfo = controlador.GetMethod(accion) ?? throw new InvalidOperationException(accion),
        };

        var contexto = new AuthorizationFilterContext(new ActionContext(http, new RouteData(), descriptor), []);
        await new ModuloAutorizacionFilter().OnAuthorizationAsync(contexto);
        return contexto.Result;
    }

    private static void Denegado(IActionResult? resultado)
        => Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(resultado).StatusCode);

    [Fact]
    public async Task LasAdendas_PidenSuModuloAunqueElPadronSeaDeLecturaLibre()
    {
        // Un rol sin 13 ni 5014 (Contabilidad) no lee las adendas; Cobranzas (13) sí.
        Denegado(await Autorizar(typeof(PadronController), nameof(PadronController.GetAmpliaciones), "GET", "18,19"));
        Assert.Null(await Autorizar(typeof(PadronController), nameof(PadronController.GetAmpliaciones), "GET", "13"));
    }

    [Theory]
    [InlineData("31")]   // Egreso de Caja (Contabilidad lo usa para elegir tienda)
    [InlineData("40")]   // Ocupación
    [InlineData("25")]   // Deuda de Alquiler
    [InlineData("30")]   // Cobranzas
    [InlineData("33")]   // Cuenta Corriente
    [InlineData("5014")] // Contratos
    public async Task LaListaDelPadron_LaLeenLasPantallasQueEligenTienda(string modulos)
    {
        Assert.Null(await Autorizar(typeof(PadronController), nameof(PadronController.GetByEmpresa), "GET", modulos));
    }

    [Fact]
    public async Task LaListaDelPadron_YaNoLaLeeCualquierSesion()
    {
        // F-05: un rol sin ninguna pantalla que elija tienda (solo Lectura de Luz y Tipo de Cambio) ya no ve los contratos.
        Denegado(await Autorizar(typeof(PadronController), nameof(PadronController.GetByEmpresa), "GET", "18,19"));
        // Escribir no es leer: pide el módulo.
        Denegado(await Autorizar(typeof(PadronController), nameof(PadronController.Create), "POST", "18"));
    }

    [Theory]
    [InlineData("13")]
    [InlineData("5014")]
    public async Task ElContrato_LoBajanCobranzasYContratos(string modulos)
    {
        Assert.Null(await Autorizar(typeof(ContratoDocumentoController), nameof(ContratoDocumentoController.DescargarWord), "GET", modulos));
        Assert.Null(await Autorizar(typeof(ContratoDocumentoController), nameof(ContratoDocumentoController.DescargarPdf), "GET", modulos));
    }

    [Fact]
    public async Task ElContrato_NoLoBajaUnRolSinEsosModulos()
    {
        Denegado(await Autorizar(typeof(ContratoDocumentoController), nameof(ContratoDocumentoController.DescargarWord), "GET", "18"));
    }

    [Fact]
    public async Task LaListaDeDescargas_SoloLaVeQuienTieneContratos()
    {
        // Cobranzas (13) baja el contrato pero no ve quién lo bajó (F-14).
        Denegado(await Autorizar(typeof(ContratoDocumentoController), nameof(ContratoDocumentoController.ListarDescargas), "GET", "13"));
        Assert.Null(await Autorizar(typeof(ContratoDocumentoController), nameof(ContratoDocumentoController.ListarDescargas), "GET", "5014"));
    }
}
