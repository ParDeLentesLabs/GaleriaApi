using System.Security.Claims;
using GaleriaApi.Api.Filters;
using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Services.Auth;
using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Domain.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// S-09 (bloqueo por intentos fallidos), S-11 y F-02 (sesiones del servidor): el ingreso y la elección de galería, probados
/// con el servicio de verdad y repositorios en memoria.
/// </summary>
public sealed class SeguridadDeIngresoTests
{
    private const string Correo = "operadora@galeria.test";

    private sealed class Entorno
    {
        public RelojDePrueba Reloj { get; } = new();
        public UsuariosEnMemoria Usuarios { get; } = new();
        public EmpresasEnMemoria Empresas { get; } = new();
        public HasherDePrueba Hasher { get; } = new();
        public BloqueosEnMemoria Bloqueos { get; } = new();
        public AvisosEnMemoria Avisos { get; } = new();
        public SesionesEnMemoria SesionesBase { get; } = new();
        public AuditoriaEnMemoria Auditoria { get; } = new();
        public TokensDePrueba Tokens { get; } = new();
        public SesionService Sesiones { get; }
        public AuthService Servicio { get; }

        public Entorno()
        {
            var roles = new RolesEnMemoria();
            roles.Agregar(1009, "Cobranzas");
            roles.Dar(7, 1009);
            Usuarios.Agregar(7, Correo);
            Empresas.Agregar(3);
            Empresas.Dar(7, 3);

            var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:ExpirationMinutes"] = "720",
            }).Build();
            Sesiones = new SesionService(SesionesBase, new SesionCache(Reloj), Reloj, configuracion);
            Servicio = new AuthService(
                Usuarios, roles, new ModulosEnMemoria(), Empresas, Hasher, Tokens, Auditoria, Bloqueos, Avisos, Sesiones, Reloj,
                NullLogger<AuthService>.Instance, configuracion);
        }

        public Task<LoginResponseDto> Ingresar(string clave, string correo = Correo, string? ip = "10.0.0.5")
            => Servicio.LoginAsync(new LoginRequestDto { EmailOrUsername = correo, Password = clave }, ip);

        public async Task<LoginResponseDto> Fallar(int veces)
        {
            LoginResponseDto? ultimo = null;
            for (var i = 0; i < veces; i++) ultimo = await Ingresar("clave-equivocada");
            return ultimo!;
        }

        public Task<LoginResponseDto> Confirmar(Guid? sesionActual = null)
            => Servicio.ConfirmarEmpresaAsync(new ConfirmarEmpresaRequestDto { UsuarioId = 7, EmpresaId = 3 },
                new ContextoDeSesion(sesionActual, "10.0.0.5", "Navegador de prueba"));
    }

    // ── S-09: bloqueo por intentos fallidos ────────────────────────────────────────────────────

    [Fact]
    public async Task CincoClavesIncorrectas_BloqueanCincoMinutos_YLaCorrectaNoEntraMientrasTanto()
    {
        var e = new Entorno();

        var cuarto = await e.Fallar(4);
        Assert.Null(cuarto.Codigo);
        Assert.Contains("Le quedan 1 intento", cuarto.Message);

        var quinto = await e.Ingresar("clave-equivocada");
        Assert.Equal("BLOQUEO_TEMPORAL", quinto.Codigo);
        Assert.Contains("5 minutos", quinto.Message);

        // Con la cuenta bloqueada ni siquiera se prueba la clave: la correcta tampoco entra.
        var verificacionesAntes = e.Hasher.Verificaciones;
        var conLaCorrecta = await e.Ingresar(HasherDePrueba.ClaveCorrecta);
        Assert.False(conLaCorrecta.Success);
        Assert.Equal("BLOQUEO_TEMPORAL", conLaCorrecta.Codigo);
        Assert.Equal(verificacionesAntes, e.Hasher.Verificaciones);
        Assert.Contains(e.Auditoria.Filas, f => f.Accion == "AUTH.LOGIN.BLOQUEO_TEMPORAL");
    }

    [Fact]
    public async Task PasadosLosCincoMinutos_LaClaveCorrectaEntra_YReiniciaTodo()
    {
        var e = new Entorno();
        await e.Fallar(5);

        e.Reloj.Avanzar(TimeSpan.FromMinutes(5).Add(TimeSpan.FromSeconds(1)));
        var r = await e.Ingresar(HasherDePrueba.ClaveCorrecta);

        Assert.True(r.Success);
        Assert.False(e.Bloqueos.De(7).HayAlgoQueReiniciar);
    }

    [Fact]
    public async Task OtrasCincoClavesIncorrectas_BloqueanLaCuenta_AvisanAlSuperAdmin_YCierranSesiones()
    {
        var e = new Entorno();
        var sesion = await e.Sesiones.CrearAsync(7, 3, e.Reloj.GetUtcNow().UtcDateTime.AddHours(12), null, null);
        await e.Fallar(5);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(6));

        var ultimo = await e.Fallar(5);

        Assert.Equal("CUENTA_BLOQUEADA", ultimo.Codigo);
        Assert.True(e.Bloqueos.De(7).CuentaBloqueada);
        var aviso = Assert.Single(e.Avisos.Avisos);
        Assert.Equal(AvisoSeguridad.TipoCuentaBloqueada, aviso.Tipo);
        Assert.Equal(7, aviso.UsuarioId);
        Assert.Contains(Correo, aviso.Titulo);
        Assert.Contains(e.Auditoria.Filas, f => f.Accion == "AUTH.CUENTA.BLOQUEADA");
        Assert.NotNull(e.SesionesBase.Sesiones[sesion.SesionId].CerradaEnUtc);
        Assert.Equal(MotivosCierreSesion.Bloqueo, e.SesionesBase.Sesiones[sesion.SesionId].MotivoCierre);
    }

    [Fact]
    public async Task UnaCuentaBloqueada_NoEntraNiConLaClaveCorrecta_NiAbreSesion()
    {
        var e = new Entorno();
        await e.Fallar(5);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(6));
        await e.Fallar(5);
        e.Reloj.Avanzar(TimeSpan.FromDays(2));

        var login = await e.Ingresar(HasherDePrueba.ClaveCorrecta);
        var galeria = await e.Confirmar();

        Assert.False(login.Success);
        Assert.Equal("CUENTA_BLOQUEADA", login.Codigo);
        Assert.False(galeria.Success);
        Assert.Equal("CUENTA_BLOQUEADA", galeria.Codigo);
        Assert.Empty(e.SesionesBase.Sesiones);
    }

    [Fact]
    public async Task UnIngresoCorrecto_ReiniciaElConteo()
    {
        var e = new Entorno();
        await e.Fallar(4);

        Assert.True((await e.Ingresar(HasherDePrueba.ClaveCorrecta)).Success);

        // Cuatro fallos más: si el conteo no se hubiera reiniciado, el primero ya bloquearía.
        var despues = await e.Fallar(4);
        Assert.Null(despues.Codigo);
        Assert.Equal(4, e.Bloqueos.De(7).Intentos);
    }

    [Fact]
    public async Task UnUsuarioQueNoExiste_NoCuenta_PeroGastaLoMismoQueUnaClaveEquivocada()
    {
        var e = new Entorno();

        var r = await e.Ingresar("lo-que-sea", "nadie@galeria.test");

        Assert.False(r.Success);
        Assert.Null(r.Codigo);
        Assert.Null(r.Message);
        Assert.Equal(1, e.Hasher.Verificaciones);
        Assert.Empty(e.Bloqueos.Estados);
        Assert.Empty(e.Avisos.Avisos);
    }

    [Fact]
    public async Task LosDosPrimerosFallos_NoDicenNada_LaPantallaPoneElMensajeGenerico()
    {
        var e = new Entorno();

        var primero = await e.Ingresar("mal");
        var segundo = await e.Ingresar("mal");

        Assert.False(primero.Success);
        Assert.Null(primero.Message);
        Assert.Null(segundo.Message);
    }

    // ── S-11 y F-02: sesiones del servidor ─────────────────────────────────────────────────────

    [Fact]
    public async Task ElegirGaleria_ConElTokenDeIngreso_AbreUnaSesionConSuLimiteYSuToken()
    {
        var e = new Entorno();

        var r = await e.Confirmar();

        Assert.True(r.Success);
        var sesion = Assert.Single(e.SesionesBase.Sesiones.Values);
        Assert.Equal(7, sesion.UsuarioId);
        Assert.Equal(3, sesion.EmpresaId);
        Assert.Equal(e.Reloj.GetUtcNow().UtcDateTime.AddMinutes(720), sesion.ExpiraEnUtc);
        Assert.Equal(sesion.SesionId, e.Tokens.UltimaSesion);
        Assert.Equal(sesion.ExpiraEnUtc, e.Tokens.UltimoVencimiento);
        Assert.Equal(sesion.ExpiraEnUtc, r.SesionExpiraEn);
        Assert.Equal(30, r.InactividadMinutos);
        Assert.Equal("10.0.0.5", sesion.Ip);
        Assert.Equal(1, e.Bloqueos.IngresosRegistrados);
    }

    [Fact]
    public async Task ElLimiteDeLaSesion_EsDeSegundosEnteros_ParaQueElTokenVenzaIgual()
    {
        // La base guarda datetime2(0) y redondea: con fracción, el token del cambio de galería vencía un segundo después.
        var e = new Entorno();
        e.Reloj.Ahora = e.Reloj.Ahora.AddMilliseconds(789);

        await e.Confirmar();

        var sesion = Assert.Single(e.SesionesBase.Sesiones.Values);
        Assert.Equal(0, sesion.ExpiraEnUtc.Ticks % TimeSpan.TicksPerSecond);
        Assert.Equal(sesion.ExpiraEnUtc, e.Tokens.UltimoVencimiento);
    }

    [Fact]
    public async Task CambiarDeGaleria_ConLaSesionAbierta_ConservaElMismoLimite_YNoAbreOtra()
    {
        var e = new Entorno();
        var primera = await e.Confirmar();
        var sesion = Assert.Single(e.SesionesBase.Sesiones.Values);

        // Dos horas después, trabajando todo el rato, elige otra galería: el token nuevo vence cuando el anterior.
        for (var i = 0; i < 6; i++)
        {
            e.Reloj.Avanzar(TimeSpan.FromMinutes(20));
            await e.Sesiones.ValidarAsync(sesion.SesionId, 7, cuentaActividad: true);
        }

        var segunda = await e.Confirmar(sesion.SesionId);

        Assert.True(segunda.Success);
        Assert.Equal(primera.SesionExpiraEn, segunda.SesionExpiraEn);
        Assert.Equal(sesion.ExpiraEnUtc, e.Tokens.UltimoVencimiento);
        Assert.Single(e.SesionesBase.Sesiones);
    }

    [Fact]
    public async Task CambiarDeGaleria_ConUnaSesionCerrada_NoRenueva()
    {
        var e = new Entorno();
        await e.Confirmar();
        var sesion = Assert.Single(e.SesionesBase.Sesiones.Values);
        await e.Sesiones.CerrarAsync(sesion.SesionId, MotivosCierreSesion.Administrador);

        var r = await e.Confirmar(sesion.SesionId);

        Assert.False(r.Success);
        Assert.Equal("SESION_CERRADA", r.Codigo);
        Assert.Single(e.SesionesBase.Sesiones);
    }

    [Fact]
    public async Task LaSesion_SeCierraPorInactividad_ConLaActividadQueSeVaGuardando()
    {
        var e = new Entorno();
        await e.Confirmar();
        var sesion = Assert.Single(e.SesionesBase.Sesiones.Values);

        e.Reloj.Avanzar(TimeSpan.FromMinutes(20));
        Assert.True((await e.Sesiones.ValidarAsync(sesion.SesionId, 7, cuentaActividad: true)).Vigente);

        // Otros 20 minutos desde el último uso: sigue vigente (cuenta desde el último uso, no desde el inicio).
        e.Reloj.Avanzar(TimeSpan.FromMinutes(20));
        Assert.True((await e.Sesiones.ValidarAsync(sesion.SesionId, 7, cuentaActividad: true)).Vigente);

        // 31 minutos sin usarla.
        e.Reloj.Avanzar(TimeSpan.FromMinutes(31));
        var r = await e.Sesiones.ValidarAsync(sesion.SesionId, 7, cuentaActividad: true);
        Assert.Equal(EstadoSesion.Inactiva, r.Estado);
        Assert.Equal("SESION_INACTIVA", r.Codigo);
    }

    [Fact]
    public async Task UnPedidoDeSegundoPlano_NoMantieneVivaLaSesion()
    {
        var e = new Entorno();
        await e.Confirmar();
        var sesion = Assert.Single(e.SesionesBase.Sesiones.Values);

        for (var i = 0; i < 4; i++)
        {
            e.Reloj.Avanzar(TimeSpan.FromMinutes(10));
            await e.Sesiones.ValidarAsync(sesion.SesionId, 7, cuentaActividad: false);
        }

        Assert.Equal(EstadoSesion.Inactiva, (await e.Sesiones.ValidarAsync(sesion.SesionId, 7, cuentaActividad: false)).Estado);
    }

    [Fact]
    public async Task AlLlegarAlLimiteDeDuracion_VenceAunqueSeUse()
    {
        var e = new Entorno();
        await e.Confirmar();
        var sesion = Assert.Single(e.SesionesBase.Sesiones.Values);

        for (var i = 0; i < 24; i++)
        {
            e.Reloj.Avanzar(TimeSpan.FromMinutes(29));
            await e.Sesiones.ValidarAsync(sesion.SesionId, 7, cuentaActividad: true);
        }

        e.Reloj.Avanzar(TimeSpan.FromMinutes(29));
        var r = await e.Sesiones.ValidarAsync(sesion.SesionId, 7, cuentaActividad: true);
        Assert.Equal(EstadoSesion.Vencida, r.Estado);
        Assert.Equal("SESION_EXPIRADA", r.Codigo);
    }

    [Fact]
    public async Task LaSesion_DeOtraPersona_NoSirve()
    {
        var e = new Entorno();
        await e.Confirmar();
        var sesion = Assert.Single(e.SesionesBase.Sesiones.Values);

        var r = await e.Sesiones.ValidarAsync(sesion.SesionId, usuarioId: 99, cuentaActividad: true);

        Assert.False(r.Vigente);
        Assert.Equal("SESION_INVALIDA", r.Codigo);
    }

    [Fact]
    public async Task CerrarLaSesion_SeNotaAlInstante_AunqueEstéEnLaCache()
    {
        var e = new Entorno();
        await e.Confirmar();
        var sesion = Assert.Single(e.SesionesBase.Sesiones.Values);
        Assert.True((await e.Sesiones.ValidarAsync(sesion.SesionId, 7, true)).Vigente);

        await e.Sesiones.CerrarDeUsuariosAsync([7], MotivosCierreSesion.Clave);

        var r = await e.Sesiones.ValidarAsync(sesion.SesionId, 7, true);
        Assert.Equal("SESION_CERRADA", r.Codigo);
        Assert.Contains("clave", r.Mensaje);
    }

    [Fact]
    public async Task LaActividad_SeGuardaComoMuchoUnaVezPorMinuto()
    {
        var e = new Entorno();
        await e.Confirmar();
        var sesion = Assert.Single(e.SesionesBase.Sesiones.Values);

        for (var i = 0; i < 20; i++)
        {
            e.Reloj.Avanzar(TimeSpan.FromSeconds(10));
            await e.Sesiones.ValidarAsync(sesion.SesionId, 7, true);
        }

        // 200 segundos con un pedido cada 10: unas 3 escrituras, no 20.
        Assert.InRange(e.SesionesBase.Toques, 1, 4);
    }

    // ── El filtro que lo hace valer en la API ──────────────────────────────────────────────────

    private static AuthorizationFilterContext Contexto(string tipoDeToken, Guid? sesionId, bool segundoPlano = false)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "7"), new("token_type", tipoDeToken) };
        if (sesionId is not null) claims.Add(new Claim("sid", sesionId.Value.ToString()));

        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "prueba")) };
        if (segundoPlano) http.Request.Headers[SesionActivaFilter.CabeceraSegundoPlano] = "1";
        return new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), []);
    }

    private static SesionActivaFilter Filtro(Entorno e) => new(e.Sesiones, NullLogger<SesionActivaFilter>.Instance);

    [Fact]
    public async Task Filtro_ConSesionVigente_Pasa()
    {
        var e = new Entorno();
        await e.Confirmar();
        var sesion = Assert.Single(e.SesionesBase.Sesiones.Values);
        var contexto = Contexto("access", sesion.SesionId);

        await Filtro(e).OnAuthorizationAsync(contexto);

        Assert.Null(contexto.Result);
    }

    [Fact]
    public async Task Filtro_SiNoSePuedeComprobarLaSesion_NoDejaPasar_Responde503()
    {
        // S-34: antes el pedido seguía si la base no respondía.
        var e = new Entorno();
        e.SesionesBase.SinBase = true;
        var contexto = Contexto("access", Guid.NewGuid());

        await Filtro(e).OnAuthorizationAsync(contexto);

        var resultado = Assert.IsType<ObjectResult>(contexto.Result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, resultado.StatusCode);
        Assert.Contains("SESION_NO_VERIFICADA", System.Text.Json.JsonSerializer.Serialize(resultado.Value));
    }

    [Fact]
    public async Task Filtro_UnTokenDeAccesoSinSesion_Responde401()
    {
        var e = new Entorno();
        var contexto = Contexto("access", sesionId: null);

        await Filtro(e).OnAuthorizationAsync(contexto);

        var resultado = Assert.IsType<ObjectResult>(contexto.Result);
        Assert.Equal(StatusCodes.Status401Unauthorized, resultado.StatusCode);
        Assert.Contains("SESION_INVALIDA", System.Text.Json.JsonSerializer.Serialize(resultado.Value));
    }

    [Fact]
    public async Task Filtro_ConSesionCerrada_Responde401ConElMotivo()
    {
        var e = new Entorno();
        await e.Confirmar();
        var sesion = Assert.Single(e.SesionesBase.Sesiones.Values);
        await e.Sesiones.CerrarAsync(sesion.SesionId, MotivosCierreSesion.Administrador);
        var contexto = Contexto("access", sesion.SesionId);

        await Filtro(e).OnAuthorizationAsync(contexto);

        var resultado = Assert.IsType<ObjectResult>(contexto.Result);
        Assert.Equal(StatusCodes.Status401Unauthorized, resultado.StatusCode);
        var json = System.Text.Json.JsonSerializer.Serialize(resultado.Value);
        Assert.Contains("SESION_CERRADA", json);
        Assert.Contains("administrador", json);
    }

    [Fact]
    public async Task Filtro_ElTokenDeIngreso_NoNecesitaSesion()
    {
        var e = new Entorno();
        var contexto = Contexto("pre_auth", sesionId: null);

        await Filtro(e).OnAuthorizationAsync(contexto);

        Assert.Null(contexto.Result);
    }

    [Fact]
    public async Task Filtro_ElPedidoDeSegundoPlano_NoCuentaComoUso()
    {
        var e = new Entorno();
        await e.Confirmar();
        var sesion = Assert.Single(e.SesionesBase.Sesiones.Values);

        e.Reloj.Avanzar(TimeSpan.FromMinutes(29));
        await Filtro(e).OnAuthorizationAsync(Contexto("access", sesion.SesionId, segundoPlano: true));
        e.Reloj.Avanzar(TimeSpan.FromMinutes(2));
        var contexto = Contexto("access", sesion.SesionId);
        await Filtro(e).OnAuthorizationAsync(contexto);

        Assert.IsType<ObjectResult>(contexto.Result);
    }

    [Fact]
    public void Configuracion_LaInactividadSePuedeCambiar_PeroNuncaMenosDeCincoMinutos()
    {
        SesionService Con(string valor) => new(new SesionesEnMemoria(), new SesionCache(new RelojDePrueba()), new RelojDePrueba(),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Sesion:InactividadMinutos"] = valor }).Build());

        Assert.Equal(TimeSpan.FromMinutes(45), Con("45").Inactividad);
        Assert.Equal(TimeSpan.FromMinutes(30), Con("2").Inactividad);
        Assert.Equal(TimeSpan.FromMinutes(30), Con("abc").Inactividad);
    }
}
