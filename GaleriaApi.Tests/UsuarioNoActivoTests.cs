using System.Reflection;
using System.Security.Claims;
using GaleriaApi.Api.Authorization;
using GaleriaApi.Api.Controllers;
using GaleriaApi.Api.Filters;
using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Interfaces.Security;
using GaleriaApi.Application.Services.Auth;
using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GaleriaApi.Tests;

// QA 123 (02/10/2026), F-01: una cuenta «Inactivo» o «Eliminado» seguía entrando con su clave, con Google y renovando la
// sesión, porque nada miraba Usuario.Estado. B-01: Contabilidad no podía abrir Detalle de Ingresos ni Reporte por Concepto.
public sealed class UsuarioNoActivoTests
{
    [Theory]
    [InlineData("Inactivo")]
    [InlineData("Eliminado")]
    public async Task Login_UsuarioDadoDeBaja_NoEntra_YQuedaElMotivoEnLaAuditoria(string estado)
    {
        var (servicio, _, auditoria) = Armar(estado);

        var r = await servicio.LoginAsync(new LoginRequestDto { EmailOrUsername = "qa@galeria.test", Password = "Clave-de-prueba-1" }, "10.0.0.1");

        Assert.False(r.Success);
        Assert.Null(r.Token);
        var fila = Assert.Single(auditoria.Filas);
        Assert.Equal("AUTH.LOGIN.FALLIDO", fila.Accion);
        Assert.Contains($"usuario {estado.ToLowerInvariant()}", fila.Detalle);
    }

    [Fact]
    public async Task Login_UsuarioActivo_Entra()
    {
        var (servicio, _, auditoria) = Armar("Activo");

        var r = await servicio.LoginAsync(new LoginRequestDto { EmailOrUsername = "qa@galeria.test", Password = "Clave-de-prueba-1" });

        Assert.True(r.Success);
        Assert.Equal("pre", r.Token);
        Assert.Equal("AUTH.LOGIN.OK", Assert.Single(auditoria.Filas).Accion);
    }

    [Theory]
    [InlineData("Inactivo")]
    [InlineData("Eliminado")]
    public async Task ConfirmarEmpresa_UsuarioDadoDeBaja_NoRenuevaLaSesion(string estado)
    {
        var (servicio, _, _) = Armar(estado);

        var r = await servicio.ConfirmarEmpresaAsync(new ConfirmarEmpresaRequestDto { UsuarioId = 7, EmpresaId = 3 }, new ContextoDeSesion(null, null, null));

        Assert.False(r.Success);
        Assert.Null(r.Token);
    }

    [Fact]
    public async Task ConfirmarEmpresa_UsuarioActivo_RecibeSesion()
    {
        var (servicio, _, _) = Armar("Activo");

        var r = await servicio.ConfirmarEmpresaAsync(new ConfirmarEmpresaRequestDto { UsuarioId = 7, EmpresaId = 3 }, new ContextoDeSesion(null, null, null));

        Assert.True(r.Success);
        Assert.Equal("access", r.Token);
    }

    [Fact]
    public async Task SelectEmpresa_YPerfil_UsuarioDadoDeBaja_NoResponden()
    {
        var (servicio, _, _) = Armar("Inactivo");

        Assert.False((await servicio.SelectEmpresaAsync(new SelectEmpresaRequestDto { UsuarioId = 7 })).Success);
        Assert.False((await servicio.GetUserProfileAsync(7, 3)).Success);
    }

    [Fact]
    public async Task Filtro_UsuarioDadoDeBaja_Responde401ConCodigo()
    {
        var usuarios = new UsuariosFalsos("Inactivo");
        var contexto = Contexto(7);

        await new EstadoUsuarioFilter(usuarios, new EstadoUsuarioCache(new RelojFijo()), NullLogger<EstadoUsuarioFilter>.Instance)
            .OnAuthorizationAsync(contexto);

        var resultado = Assert.IsType<ObjectResult>(contexto.Result);
        Assert.Equal(StatusCodes.Status401Unauthorized, resultado.StatusCode);
        Assert.Contains("USUARIO_INACTIVO", System.Text.Json.JsonSerializer.Serialize(resultado.Value));
    }

    [Fact]
    public async Task Filtro_UsuarioActivo_YSinSesion_Pasan()
    {
        var usuarios = new UsuariosFalsos("Activo");
        var filtro = new EstadoUsuarioFilter(usuarios, new EstadoUsuarioCache(new RelojFijo()), NullLogger<EstadoUsuarioFilter>.Instance);

        var conSesion = Contexto(7);
        await filtro.OnAuthorizationAsync(conSesion);
        var sinSesion = Contexto(null);
        await filtro.OnAuthorizationAsync(sinSesion);

        Assert.Null(conSesion.Result);
        Assert.Null(sinSesion.Result);
        Assert.Equal(1, usuarios.Consultas);
    }

    [Fact]
    public async Task Cache_ConsultaLaBaseUnaVezPorVigencia_YVeLaBajaAlVencer()
    {
        var usuarios = new UsuariosFalsos("Activo");
        var reloj = new RelojFijo();
        var cache = new EstadoUsuarioCache(reloj);

        Assert.True(await cache.EstaActivoAsync(7, usuarios));
        usuarios.Estado = "Inactivo";
        reloj.Ahora += TimeSpan.FromSeconds(10);
        Assert.True(await cache.EstaActivoAsync(7, usuarios));
        reloj.Ahora += EstadoUsuarioCache.Vigencia;
        Assert.False(await cache.EstaActivoAsync(7, usuarios));
        Assert.Equal(2, usuarios.Consultas);
    }

    [Fact]
    public async Task Filtro_SiLaBaseFalla_NoDejaPasar_PeroNoCortaLaSesion()
    {
        // S-34: sin poder comprobar el estado no se deja pasar; es un 503 (reintentar), no un 401 (sesión cerrada).
        var usuarios = new UsuariosFalsos("Activo") { Falla = true };
        var contexto = Contexto(7);

        await new EstadoUsuarioFilter(usuarios, new EstadoUsuarioCache(new RelojFijo()), NullLogger<EstadoUsuarioFilter>.Instance)
            .OnAuthorizationAsync(contexto);

        var resultado = Assert.IsType<Microsoft.AspNetCore.Mvc.ObjectResult>(contexto.Result);
        Assert.Equal(503, resultado.StatusCode);
    }

    [Theory]
    [InlineData(3013)] // Detalle de ingresos
    [InlineData(4027)] // Reporte por concepto
    [InlineData(30)]   // Cobranza
    [InlineData(34)]   // Anulación de recibos
    [InlineData(36)]   // Control de cobranza
    public void Historial_LoAbrenTodasLasPantallasQueLoUsan(int modulo)
    {
        var metodo = typeof(CobranzasController).GetMethod(nameof(CobranzasController.ObtenerHistorial))!;
        var atributo = metodo.GetCustomAttribute<ModuloAttribute>();

        Assert.NotNull(atributo);
        Assert.Contains(modulo, atributo!.ModuloIds);
    }

    // ── armado ─────────────────────────────────────────────────────────────────────────────

    private static (AuthService, UsuariosFalsos, AuditoriaFalsa) Armar(string estado)
    {
        var usuarios = new UsuariosFalsos(estado);
        var auditoria = new AuditoriaFalsa();
        var reloj = new RelojDePrueba();
        var configuracion = new ConfigurationBuilder().Build();
        var sesiones = new SesionService(new SesionesEnMemoria(), new SesionCache(reloj), reloj, configuracion);
        var servicio = new AuthService(
            usuarios, new RolesFalsos(), new ModulosFalsos(), new EmpresasFalsas(), new ClaveSiempreValida(),
            new TokensFalsos(), auditoria, new BloqueosEnMemoria(), new AvisosEnMemoria(), sesiones, reloj,
            NullLogger<AuthService>.Instance, configuracion);
        return (servicio, usuarios, auditoria);
    }

    private static AuthorizationFilterContext Contexto(int? usuarioId)
    {
        var http = new DefaultHttpContext();
        if (usuarioId is not null)
        {
            http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, usuarioId.ToString()!)], "prueba"));
        }

        return new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), []);
    }

    private sealed class RelojFijo : TimeProvider
    {
        public DateTimeOffset Ahora { get; set; } = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Ahora;
    }

    private sealed class UsuariosFalsos(string estado) : IUsuarioRepository
    {
        public string Estado { get; set; } = estado;
        public bool Falla { get; init; }
        public int Consultas { get; private set; }

        private Usuario Usuario() => new()
        {
            UsuarioId = 7, Email = "qa@galeria.test", Nombre = "QA", Estado = Estado,
            PasswordHash = [1], PasswordSalt = [2], Iteraciones = 1,
        };

        public Task<Usuario?> ObtenerPorEmailONombreUsuarioAsync(string? emailNormalizado, string? nombreUsuario)
            => Task.FromResult<Usuario?>(Usuario());

        public Task<Usuario?> ObtenerPorIdAsync(int usuarioId)
        {
            Consultas++;
            if (Falla) throw new InvalidOperationException("base caída");
            return Task.FromResult<Usuario?>(Usuario());
        }

        public Task<int> InsertarUsuarioAsync(string nombre, string? apellido, string email, string emailNormalizado, string? nombreUsuario, byte[] passwordHash, byte[] passwordSalt, string hashAlgorithm, int iteraciones) => throw new NotImplementedException();
        public Task<bool> ExistePorEmailAsync(string email) => throw new NotImplementedException();
        public Task<int> ActualizarAsync(int usuarioId, string nombre, string? apellido, string email, string? nombreUsuario, string? telefono, string? estado) => throw new NotImplementedException();
        public Task<bool> ActualizarEstadoAsync(int usuarioId, string estado) => throw new NotImplementedException();
        public Task<bool> ActualizarPasswordAsync(int usuarioId, byte[] passwordHash, byte[] passwordSalt, string hashAlgorithm, int iteraciones) => throw new NotImplementedException();
        public Task<(byte[] Hash, byte[] Salt, int Iteraciones)?> ObtenerCredencialesAsync(int usuarioId) => throw new NotImplementedException();
        public Task<bool> ExisteOtroConEmailAsync(int usuarioId, string emailNormalizado) => throw new NotImplementedException();
        public Task<List<Usuario>> ListarAsync() => throw new NotImplementedException();
    }

    private sealed class EmpresasFalsas : IEmpresaRepository
    {
        private static readonly Empresa Galeria = new() { EmpresaId = 3, RazonSocial = "Galería de prueba", Activo = true };
        public Task<List<Empresa>> ListarPorUsuarioAsync(int usuarioId) => Task.FromResult(new List<Empresa> { Galeria });
        public Task<Empresa?> ObtenerPorIdAsync(int empresaId) => Task.FromResult<Empresa?>(empresaId == 3 ? Galeria : null);
        public Task<bool> UsuarioTieneAccesoAsync(int usuarioId, int empresaId) => Task.FromResult(empresaId == 3);
        public Task<List<Empresa>> ListarActivasAsync() => Task.FromResult(new List<Empresa> { Galeria });
        public Task<bool> AsignarUsuarioAEmpresaAsync(int usuarioId, int empresaId) => throw new NotImplementedException();
        public Task<bool> RevocarUsuarioDeEmpresaAsync(int usuarioId, int empresaId) => throw new NotImplementedException();
        public Task ReemplazarEmpresasDeUsuarioAsync(int usuarioId, IReadOnlyCollection<int> empresaIds) => throw new NotImplementedException();
    }

    private sealed class RolesFalsos : IRolRepository
    {
        public Task<List<Rol>> ListarPorUsuarioAsync(int usuarioId) => Task.FromResult(new List<Rol> { new() { RoleId = 9, Name = "AdminGaleria" } });
        public Task<bool> EsSoloLecturaAsync(int usuarioId) => Task.FromResult(false);
        public Task<List<Rol>> ListarAsync() => throw new NotImplementedException();
        public Task<Rol?> ObtenerPorIdAsync(int rolId) => throw new NotImplementedException();
        public Task AsignarRolAUsuarioAsync(int usuarioId, int rolId) => throw new NotImplementedException();
        public Task<Dictionary<int, List<string>>> ListarRolesDeTodosAsync() => throw new NotImplementedException();
        public Task<bool> RevocarRolDeUsuarioAsync(int usuarioId, int rolId) => throw new NotImplementedException();
    }

    private sealed class ModulosFalsos : IModuloRepository
    {
        public Task<List<Modulo>> ListarPorUsuarioAsync(int usuarioId) => Task.FromResult(new List<Modulo>());
        public Task<List<Modulo>> ListarCatalogoAsync() => throw new NotImplementedException();
        public Task<List<Modulo>> ListarPorRoleAsync(int roleId) => throw new NotImplementedException();
        public Task<List<int>> ListarModuloIdsPorRolAsync(int roleId) => throw new NotImplementedException();
        public Task<Dictionary<int, List<int>>> ListarModuloIdsDeTodosLosRolesAsync() => throw new NotImplementedException();
        public Task ReemplazarModulosPorRolAsync(int roleId, IReadOnlyCollection<int> moduloIds) => throw new NotImplementedException();
    }

    private sealed class ClaveSiempreValida : IPasswordHasher
    {
        public (byte[] hash, byte[] salt, string algorithm, int iterations) HashPassword(string password) => ([1], [2], "PBKDF2", 1);
        public bool VerifyPassword(string password, byte[] storedHash, byte[] storedSalt, int iterations) => true;
    }

    private sealed class TokensFalsos : IJwtTokenGenerator
    {
        public (string token, DateTime expiration) GeneratePreAuthToken(Usuario usuario) => ("pre", DateTime.UtcNow.AddMinutes(5));
        public (string token, DateTime expiration) GenerateToken(Usuario usuario, List<string> roles) => ("access", DateTime.UtcNow.AddHours(12));
        public (string token, DateTime expiration) GenerateToken(Usuario usuario, List<string> roles, int? empresaId, string? empresaNombre, bool soloLectura = false, IReadOnlyCollection<int>? moduloIds = null, Guid? sesionId = null, DateTime? venceUtc = null)
            => ("access", venceUtc ?? DateTime.UtcNow.AddHours(12));
        public ClaimsPrincipal? ValidateToken(string token) => null;
    }

    private sealed class AuditoriaFalsa : IAuditoriaSeguridadRepository
    {
        public List<(string Accion, string? Detalle)> Filas { get; } = [];

        public Task RegistrarAsync(int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle)
        {
            Filas.Add((accion, detalle));
            return Task.CompletedTask;
        }

        public Task<List<(long id, int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle, DateTime fechaUtc)>>
            ListarAsync(int? actorUsuarioId = null, string? accion = null, DateTime? desdeUtc = null, DateTime? hastaUtc = null, int take = 100)
            => throw new NotImplementedException();
    }
}
