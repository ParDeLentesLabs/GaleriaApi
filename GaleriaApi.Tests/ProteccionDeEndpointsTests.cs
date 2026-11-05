using System.Reflection;
using System.Security.Claims;
using System.Text;
using GaleriaApi.Api.Authorization;
using GaleriaApi.Api.Controllers;
using GaleriaApi.Api.Filters;
using GaleriaApi.Infrastructure.Repositories.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// M-11 del CODIGO 123: la regla efectiva de cada endpoint (quién puede llamarlo) sale de los atributos de la clase y de la
/// acción, y antes se calculaba a mano en cada revisión. Esta prueba la calcula por reflexión, con los mismos criterios de
/// los filtros (<c>ModuloAutorizacionFilter</c>, <c>SoloLecturaFilter</c>, <c>SoloAdministracionAttribute</c>), y la compara con
/// la foto de <c>Datos/proteccion_endpoints.txt</c>: cualquier cambio de protección —un endpoint nuevo, un módulo distinto,
/// una lectura que se abre o se cierra— hace fallar la prueba y se ve en el PR como un cambio de ese archivo.
///
/// Para aceptar un cambio a propósito: <c>ACTUALIZAR_PROTECCION=1 dotnet test --filter ProteccionDeEndpointsTests</c> reescribe
/// la foto y se revisa en el diff antes de subirla.
/// </summary>
public sealed class ProteccionDeEndpointsTests
{
    private const string ArchivoFoto = "proteccion_endpoints.txt";
    private static readonly string[] VerbosDeLectura = ["GET", "HEAD", "OPTIONS"];

    // ── Cálculo de la regla efectiva ─────────────────────────────────────────────────────────────

    private static T? Atributo<T>(MethodInfo accion) where T : Attribute =>
        accion.GetCustomAttribute<T>() ?? accion.DeclaringType!.GetCustomAttribute<T>();

    private static string Autenticacion(MethodInfo accion)
    {
        if (Atributo<AllowAnonymousAttribute>(accion) is not null) return "anonimo";

        // La política de la acción manda sobre la de la clase.
        var autorizar = accion.GetCustomAttributes<AuthorizeAttribute>().FirstOrDefault()
                     ?? accion.DeclaringType!.GetCustomAttributes<AuthorizeAttribute>().FirstOrDefault();
        return autorizar is null ? "sin-autenticar" : autorizar.Policy ?? (autorizar.Roles is { Length: > 0 } ? $"roles:{autorizar.Roles}" : "autenticado");
    }

    /// <summary>
    /// Quién entra, como lo decide <c>ModuloAutorizacionFilter</c>: libre, lectura libre (solo los GET), los módulos que pide, o
    /// solo el SuperAdmin cuando no dice nada (se deniega por omisión).
    /// </summary>
    private static string Modulos(MethodInfo accion, bool esLectura)
    {
        if (Atributo<AccesoLibreAttribute>(accion) is not null) return "acceso-libre";

        var moduloDeLaAccion = accion.GetCustomAttribute<ModuloAttribute>();
        // La lectura libre de la clase no pisa el [Modulo] propio de la acción; la de la acción sí manda.
        var lecturaLibre = accion.GetCustomAttribute<LecturaLibreAttribute>() is not null
                        || (moduloDeLaAccion is null && accion.DeclaringType!.GetCustomAttribute<LecturaLibreAttribute>() is not null);
        if (esLectura && lecturaLibre) return "lectura-libre";

        var requeridos = moduloDeLaAccion?.ModuloIds ?? accion.DeclaringType!.GetCustomAttribute<ModuloAttribute>()?.ModuloIds;
        return requeridos is { Length: > 0 }
            ? "modulo(" + string.Join(",", requeridos.OrderBy(m => m)) + ")"
            : "solo-superadmin";
    }

    private static string Ruta(MethodInfo accion, HttpMethodAttribute http)
    {
        var raiz = accion.DeclaringType!.GetCustomAttribute<RouteAttribute>()?.Template ?? string.Empty;
        var propia = http.Template ?? string.Empty;
        var controlador = accion.DeclaringType.Name.Replace("Controller", string.Empty, StringComparison.Ordinal);
        var ruta = (raiz + "/" + propia).Replace("[controller]", controlador.ToLowerInvariant(), StringComparison.Ordinal);
        return "/" + string.Join('/', ruta.Split('/', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Una línea por endpoint: verbo, ruta, autenticación y quién entra, más las marcas que pone la acción.</summary>
    public static IReadOnlyList<string> Foto()
    {
        var lineas = new List<string>();

        var controladores = typeof(HistorialController).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ControllerBase).IsAssignableFrom(t));

        foreach (var controlador in controladores)
        {
            foreach (var accion in controlador.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                foreach (var http in accion.GetCustomAttributes<HttpMethodAttribute>())
                {
                    foreach (var verbo in http.HttpMethods)
                    {
                        var esLectura = VerbosDeLectura.Contains(verbo, StringComparer.OrdinalIgnoreCase);
                        var marcas = new List<string>();
                        if (Atributo<SoloAdministracionAttribute>(accion) is not null) marcas.Add("solo-administracion");
                        if (accion.GetCustomAttribute<ConsultaPorPostAttribute>() is not null) marcas.Add("consulta-por-post");

                        var partes = new[] { $"{verbo} {Ruta(accion, http)}", Autenticacion(accion), Modulos(accion, esLectura) }
                            .Concat(marcas);
                        lineas.Add(string.Join(" | ", partes));
                    }
                }
            }
        }

        return lineas.OrderBy(l => l, StringComparer.Ordinal).ToList();
    }

    // ── La foto ──────────────────────────────────────────────────────────────────────────────────

    private static string RutaDeLaFoto()
    {
        // La del repo, junto al código de la prueba (es la que se reescribe y se sube); sin el código fuente, la copia de la salida.
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "GaleriaApi.Tests.csproj")))
            {
                return Path.Combine(dir.FullName, "Datos", ArchivoFoto);
            }
        }

        return Path.Combine(AppContext.BaseDirectory, "Datos", ArchivoFoto);
    }

    private static string Encabezado() =>
        "# Foto de la protección de cada endpoint (M-11 del CODIGO 123). La genera ProteccionDeEndpointsTests: no se edita a mano.\n"
        + "# VERBO ruta | autenticación | quién entra [| marcas]\n"
        + "#   acceso-libre = cualquier sesión · lectura-libre = cualquier sesión, solo para leer (GET) · modulo(n,…) = necesita alguno\n"
        + "#   de esos módulos · solo-superadmin = ningún atributo: se deniega por omisión · solo-administracion = además AdminGaleria\n"
        + "#   o SuperAdmin · consulta-por-post = POST de solo lectura que el rol de consulta sí puede hacer\n";

    [Fact]
    public void LaProteccionDeCadaEndpoint_EsLaDeLaFoto()
    {
        var actual = Foto();
        var ruta = RutaDeLaFoto();

        if (Environment.GetEnvironmentVariable("ACTUALIZAR_PROTECCION") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
            File.WriteAllText(ruta, Encabezado() + string.Join("\n", actual) + "\n", new UTF8Encoding(false));
            return;
        }

        Assert.True(File.Exists(ruta), $"Falta la foto {ruta}: se crea con ACTUALIZAR_PROTECCION=1.");
        var esperado = File.ReadAllLines(ruta).Where(l => l.Length > 0 && l[0] != '#').ToList();

        var nuevos = actual.Except(esperado).ToList();
        var quitados = esperado.Except(actual).ToList();
        if (nuevos.Count == 0 && quitados.Count == 0) return;

        var mensaje = new StringBuilder("La protección de los endpoints cambió. Si es a propósito, reescribe la foto con ACTUALIZAR_PROTECCION=1 y revisa el diff.\n");
        foreach (var l in quitados) mensaje.AppendLine("  - " + l);
        foreach (var l in nuevos) mensaje.AppendLine("  + " + l);
        Assert.Fail(mensaje.ToString());
    }

    // ── Lo que ve cada rol (con los módulos que reparte el RolesSeeder) ──────────────────────────────────────────

    private static string Modulos(string campo)
    {
        var lista = (int[])typeof(RolesSeeder).GetField(campo, BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        return string.Join(",", lista);
    }

    private static string Cobranzas => Modulos("ModulosCobranzas");
    private static string Contabilidad => Modulos("ModulosContabilidad");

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

    private static void Denegado(IActionResult? resultado) =>
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(resultado).StatusCode);

    [Fact]
    public async Task Contabilidad_NoLeeNiEscribeLoQueNoEsDeSusPantallas()
    {
        var ct = Contabilidad;

        // F-05: datos personales sin pantalla suya.
        Denegado(await Autorizar(typeof(LocalesComercialesController), nameof(LocalesComercialesController.GetPropietarios), "GET", ct));
        Denegado(await Autorizar(typeof(LocalesComercialesController), nameof(LocalesComercialesController.GetDocumentos), "GET", ct));
        Denegado(await Autorizar(typeof(LocalesComercialesController), nameof(LocalesComercialesController.GetDocumentoArchivo), "GET", ct));
        Denegado(await Autorizar(typeof(LocalesComercialesController), nameof(LocalesComercialesController.GetAll), "GET", ct));
        Denegado(await Autorizar(typeof(InquilinosController), nameof(InquilinosController.GetByEmpresa), "GET", ct));
        Denegado(await Autorizar(typeof(PadronController), nameof(PadronController.GetPaged), "GET", ct));
        Denegado(await Autorizar(typeof(PadronController), nameof(PadronController.GetParaGestionar), "GET", ct));
        Denegado(await Autorizar(typeof(SituacionActualController), nameof(SituacionActualController.GetByEmpresa), "GET", ct));
        Denegado(await Autorizar(typeof(SituacionActualController), nameof(SituacionActualController.GetHistorial), "GET", ct));

        // Configuración del sistema: ni leerla.
        Denegado(await Autorizar(typeof(ConstantesController), nameof(ConstantesController.Listar), "GET", ct));
        Denegado(await Autorizar(typeof(SeriesController), nameof(SeriesController.Listar), "GET", ct));
        Denegado(await Autorizar(typeof(ConfiguracionGaleriaController), "Get", "GET", ct));

        // B-12: lecturas de agua y de luz, y la lectura de energía, son de otras pantallas.
        Denegado(await Autorizar(typeof(GastosMantenimientoController), nameof(GastosMantenimientoController.ActualizarLecturasAgua), "PUT", ct));
        Denegado(await Autorizar(typeof(GastosMantenimientoController), nameof(GastosMantenimientoController.ActualizarLecturas), "PUT", ct));
        Denegado(await Autorizar(typeof(GastosMantenimientoController), nameof(GastosMantenimientoController.GetPadronAgua), "GET", ct));

        // A5: las constantes de impuestos son configuración del sistema; Datos SUNAT las lee pero no las cambia.
        Assert.Null(await Autorizar(typeof(ImpuestosController), nameof(ImpuestosController.ObtenerConstantes), "GET", ct));
        Denegado(await Autorizar(typeof(ImpuestosController), nameof(ImpuestosController.GuardarConstantes), "PUT", ct));
    }

    [Fact]
    public async Task Contabilidad_SiTieneLoQueNecesitaSuTrabajo()
    {
        var ct = Contabilidad;

        // Egreso de Caja y Ocupación eligen tienda con la lista del padrón; Gastos de Mantenimiento genera con su módulo (29).
        Assert.Null(await Autorizar(typeof(PadronController), nameof(PadronController.GetByEmpresa), "GET", ct));
        Assert.Null(await Autorizar(typeof(GastosMantenimientoController), nameof(GastosMantenimientoController.Generar), "POST", ct));
        Assert.Null(await Autorizar(typeof(GastosMantenimientoController), nameof(GastosMantenimientoController.GetPadron), "GET", ct));
    }

    [Fact]
    public async Task Cobranzas_VeLoDeSuPadron_PeroNoLasTiendasNiLasLecturasDeOtrasPantallas()
    {
        var co = Cobranzas;

        // Ver Padrón (13) elige inquilino y tienda y mira el saldo de cada contrato.
        Assert.Null(await Autorizar(typeof(InquilinosController), nameof(InquilinosController.GetByEmpresa), "GET", co));
        Assert.Null(await Autorizar(typeof(LocalesComercialesController), nameof(LocalesComercialesController.GetAll), "GET", co));
        Assert.Null(await Autorizar(typeof(SituacionActualController), nameof(SituacionActualController.GetByEmpresa), "GET", co));
        Assert.Null(await Autorizar(typeof(PadronController), nameof(PadronController.GetPaged), "GET", co));

        // Lectura de Luz (18) carga la lectura manual, no corrige anterior ni actual (B-12).
        Assert.Null(await Autorizar(typeof(EnergiaController), nameof(EnergiaController.LecturasManuales), "PUT", co));
        Denegado(await Autorizar(typeof(EnergiaController), nameof(EnergiaController.Lectura), "PUT", co));

        // Sin la pantalla de Tiendas no ve propietarios ni documentos (F-05).
        Denegado(await Autorizar(typeof(LocalesComercialesController), nameof(LocalesComercialesController.GetPropietarios), "GET", co));
        Denegado(await Autorizar(typeof(LocalesComercialesController), nameof(LocalesComercialesController.GetDocumentos), "GET", co));
    }

    [Theory]
    [InlineData("13", true)]       // Padrón
    [InlineData("5014", true)]     // Contratos
    [InlineData("1016", false)]    // Inquilinos
    [InlineData("42", false)]      // Impuestos
    public async Task LaAnulacionDeUnContrato_PideLaPantallaDelContrato(string modulos, bool permitido)
    {
        var resultado = await Autorizar(typeof(PadronController), nameof(PadronController.GetAnulacion), "GET", modulos);

        if (permitido) Assert.Null(resultado);
        else Denegado(resultado);
    }

    // ── Consulta por POST (B-49) ─────────────────────────────────────────────────────────────────────────────

    private static async Task<IActionResult?> SoloLectura(Type controlador, string accion, string metodo, string ruta)
    {
        var identidad = new ClaimsIdentity(new[] { new Claim("solo_lectura", "true") }, "prueba");
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(identidad) };
        http.Request.Method = metodo;
        http.Request.Path = ruta;
        var metodoInfo = controlador.GetMethod(accion) ?? throw new InvalidOperationException(accion);
        var descriptor = new ControllerActionDescriptor
        {
            ControllerTypeInfo = controlador.GetTypeInfo(),
            MethodInfo = metodoInfo,
            EndpointMetadata = metodoInfo.GetCustomAttributes(true).Cast<object>().ToList(),
        };

        var contexto = new AuthorizationFilterContext(new ActionContext(http, new RouteData(), descriptor), []);
        await new SoloLecturaFilter().OnAuthorizationAsync(contexto);
        return contexto.Result;
    }

    [Fact]
    public async Task ElRolDeConsulta_VeLaVistaPreviaDelMemorandum_PeroNoLoEmite()
    {
        Assert.Null(await SoloLectura(typeof(MemorandumController), nameof(MemorandumController.Preview), "POST", "/api/memorandum/preview"));

        var emitir = await SoloLectura(typeof(MemorandumController), nameof(MemorandumController.Emitir), "POST", "/api/memorandum/emitir");
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(emitir).StatusCode);
    }

    [Fact]
    public void LaConsultaPorPost_SoloEstaDondeLaAccionNoEscribe()
    {
        // Cada POST de solo consulta se declara aquí a propósito: agregar uno nuevo exige tocar esta prueba y la foto.
        var marcadas = Foto().Where(l => l.Contains("consulta-por-post", StringComparison.Ordinal)).ToList();

        Assert.Equal(["POST /api/memorandum/preview | AccessToken | modulo(13,35,1016) | consulta-por-post"], marcadas);
    }

    // ── Reglas que no deben cambiar ──────────────────────────────────────────────────────────────

    [Fact]
    public void NingunEndpointDeNegocioEstaSinAutenticar()
    {
        // Solo el ingreso, la salud del servicio y lo público necesitan responder sin sesión.
        var sinSesion = Foto().Where(l => l.Contains("| anonimo |", StringComparison.Ordinal) || l.Contains("| sin-autenticar |", StringComparison.Ordinal)).ToList();

        Assert.All(sinSesion, l => Assert.True(
            l.Contains("/api/auth/", StringComparison.Ordinal) || l.Contains("/health", StringComparison.OrdinalIgnoreCase) || l.Contains("/api/util/", StringComparison.OrdinalIgnoreCase),
            $"Un endpoint de negocio responde sin sesión: {l}"));
    }

    [Fact]
    public void LaLecturaLibre_NoAbreLosDatosPersonales()
    {
        // F-05: propietarios, documentos, inquilinos, padrón y contratos tienen datos personales: cada uno pide su pantalla.
        // (Lo que sí queda abierto a cualquier sesión son los datos de apoyo sin personas: pisos, tipo de cambio, series…)
        var abiertas = Foto()
            .Where(l => l.Contains("| lectura-libre", StringComparison.Ordinal) || l.Contains("| acceso-libre", StringComparison.Ordinal))
            // Con [SoloAdministracion] no queda abierto: lo ven solo el administrador de la galería y el SuperAdmin (la
            // plantilla del contrato, que no tiene datos de personas).
            .Where(l => !l.Contains("| solo-administracion", StringComparison.Ordinal))
            .Where(l => new[] { "propietario", "documento", "inquilino", "padron", "contrato", "situacion-actual" }.Any(p => l.Contains(p, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.True(abiertas.Count == 0, "Datos personales abiertos a cualquier sesión:\n  " + string.Join("\n  ", abiertas));
    }
}
