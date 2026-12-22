using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Services.Auth;
using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// F-03 (máximo 3 SuperAdmin y lista autorizada), el alcance de los administradores de galería (AdminGaleria), M-10 y S-19
/// (la clave solo la cambia la administración) y el cierre de sesiones cuando cambia algo de una persona (S-11).
/// </summary>
public sealed class AccesosAlcanceTests
{
    private const int RolSuperAdmin = 13;
    private const int RolAdmin = 9;
    private const int RolCobranzas = 1009;

    private sealed class Entorno
    {
        public UsuariosEnMemoria Usuarios { get; } = new();
        public RolesEnMemoria Roles { get; } = new();
        public EmpresasEnMemoria Empresas { get; } = new();
        public AuditoriaEnMemoria Auditoria { get; } = new();
        public BloqueosEnMemoria Bloqueos { get; } = new();
        public AvisosEnMemoria Avisos { get; } = new();
        public SesionesEnMemoria SesionesBase { get; } = new();
        public ModulosEnMemoria Modulos { get; } = new();
        public RelojDePrueba Reloj { get; } = new();
        public AccesosService Servicio { get; private set; } = null!;
        public SesionService Sesiones { get; private set; } = null!;

        public ActorAccesos Super => new(1, EsSuperAdmin: true);
        public ActorAccesos Admin => new(10, EsSuperAdmin: false);

        public Entorno(params string[] superAdminsPermitidos)
        {
            Roles.Agregar(RolSuperAdmin, "SuperAdmin");
            Roles.Agregar(RolAdmin, "AdminGaleria");
            Roles.Agregar(RolCobranzas, "Cobranzas");
            Roles.Agregar(5, "Moderador", activo: false);
            Empresas.Agregar(3);
            Empresas.Agregar(4);
            Modulos.Catalogo.Add(new Modulo { ModuloId = 30 });

            // Un SuperAdmin (1), un administrador de la galería 3 (10), una cobradora de la 3 (20) y otra de la 4 (30).
            Usuarios.Agregar(1, "super@galeria.test");
            Roles.Dar(1, RolSuperAdmin);
            Usuarios.Agregar(10, "admin@galeria.test");
            Roles.Dar(10, RolAdmin);
            Empresas.Dar(10, 3);
            Usuarios.Agregar(20, "cobradora3@galeria.test");
            Roles.Dar(20, RolCobranzas);
            Empresas.Dar(20, 3);
            Usuarios.Agregar(30, "cobradora4@galeria.test");
            Roles.Dar(30, RolCobranzas);
            Empresas.Dar(30, 4);

            Armar(superAdminsPermitidos);
        }

        public void Armar(string[] superAdminsPermitidos)
        {
            var datos = new Dictionary<string, string?>();
            for (var i = 0; i < superAdminsPermitidos.Length; i++) datos[$"Seguridad:SuperAdminsPermitidos:{i}"] = superAdminsPermitidos[i];
            Armar(datos);
        }

        /// <summary>La lista como llega al servidor: una sola variable de entorno con los correos separados por coma.</summary>
        public void ArmarConVariable(string valor) =>
            Armar(new Dictionary<string, string?> { ["Seguridad:SuperAdminsPermitidos"] = valor });

        private void Armar(Dictionary<string, string?> datos)
        {
            var configuracion = new ConfigurationBuilder().AddInMemoryCollection(datos).Build();

            Sesiones = new SesionService(SesionesBase, new SesionCache(Reloj), Reloj, configuracion);
            Servicio = new AccesosService(
                Roles, Usuarios, Empresas, Modulos, Auditoria, new HasherDePrueba(),
                new ControlEnMemoria(Usuarios, Roles, Empresas), Bloqueos, Avisos, Sesiones, configuracion,
                NullLogger<AccesosService>.Instance);
        }

        public SesionUsuario AbrirSesion(int usuarioId)
        {
            var sesion = new SesionUsuario
            {
                SesionId = Guid.NewGuid(), UsuarioId = usuarioId, EmpresaId = 3,
                InicioUtc = Reloj.GetUtcNow().UtcDateTime, UltimaActividadUtc = Reloj.GetUtcNow().UtcDateTime,
                ExpiraEnUtc = Reloj.GetUtcNow().UtcDateTime.AddHours(12),
            };
            SesionesBase.Sesiones[sesion.SesionId] = sesion;
            return sesion;
        }

        public Usuario NuevoUsuario(int id, string correo, bool superAdmin = false)
        {
            var usuario = Usuarios.Agregar(id, correo);
            if (superAdmin) Roles.Dar(id, RolSuperAdmin);
            return usuario;
        }
    }

    private static CrearUsuarioAccesoRequestDto Alta(string correo, int rolId, params int[] galerias) => new()
    {
        Nombre = "Nuevo", Email = correo, Password = "Clave-inicial-1", RolId = rolId, EmpresaIds = [.. galerias],
    };

    // ── F-03: tope y lista de SuperAdmin ───────────────────────────────────────────────────────

    [Fact]
    public async Task ConTresSuperAdmin_NoSeDaElRolAUnCuarto()
    {
        var e = new Entorno();
        e.NuevoUsuario(2, "dos@galeria.test", superAdmin: true);
        e.NuevoUsuario(3, "tres@galeria.test", superAdmin: true);
        var cuarto = e.NuevoUsuario(4, "cuatro@galeria.test");
        e.Empresas.Dar(4, 3);

        var r = await e.Servicio.AsignarRolAUsuarioAsync(cuarto.UsuarioId, RolSuperAdmin, e.Super);

        Assert.False(r.Success);
        Assert.Contains("máximo", r.Message);
        Assert.DoesNotContain(RolSuperAdmin, e.Roles.RolesDe.GetValueOrDefault(4) ?? []);
    }

    [Fact]
    public async Task ConDosSuperAdmin_SeDaElRolAUnTercero()
    {
        var e = new Entorno();
        e.NuevoUsuario(2, "dos@galeria.test", superAdmin: true);
        var tercero = e.NuevoUsuario(3, "tres@galeria.test");
        e.Empresas.Dar(3, 3);

        var r = await e.Servicio.AsignarRolAUsuarioAsync(tercero.UsuarioId, RolSuperAdmin, e.Super);

        Assert.True(r.Success);
        Assert.Contains(RolSuperAdmin, e.Roles.RolesDe[3]);
    }

    [Fact]
    public async Task ConListaAutorizada_SoloEsosCorreosPuedenSerSuperAdmin()
    {
        var e = new Entorno("autorizado@galeria.test");
        var intruso = e.NuevoUsuario(2, "intruso@galeria.test");
        var autorizado = e.NuevoUsuario(3, "autorizado@galeria.test");

        var no = await e.Servicio.AsignarRolAUsuarioAsync(intruso.UsuarioId, RolSuperAdmin, e.Super);
        var si = await e.Servicio.AsignarRolAUsuarioAsync(autorizado.UsuarioId, RolSuperAdmin, e.Super);

        Assert.False(no.Success);
        Assert.Contains("lista", no.Message);
        Assert.True(si.Success);
    }

    [Theory]
    [InlineData("autorizado@galeria.test,otro@galeria.test")]
    [InlineData(" otro@galeria.test ; AUTORIZADO@galeria.test ")]
    public async Task LaListaPuedeVenirEnUnaSolaVariableDeEntorno_SeparadaPorComaOPuntoYComa(string valor)
    {
        var e = new Entorno();
        e.ArmarConVariable(valor);
        var intruso = e.NuevoUsuario(2, "intruso@galeria.test");
        var autorizado = e.NuevoUsuario(3, "autorizado@galeria.test");

        var no = await e.Servicio.AsignarRolAUsuarioAsync(intruso.UsuarioId, RolSuperAdmin, e.Super);
        var si = await e.Servicio.AsignarRolAUsuarioAsync(autorizado.UsuarioId, RolSuperAdmin, e.Super);

        Assert.False(no.Success);
        Assert.Contains("lista", no.Message);
        Assert.True(si.Success);
    }

    [Fact]
    public async Task CrearUnSuperAdmin_SigueLasMismasReglas()
    {
        var e = new Entorno();
        e.NuevoUsuario(2, "dos@galeria.test", superAdmin: true);
        e.NuevoUsuario(3, "tres@galeria.test", superAdmin: true);

        var r = await e.Servicio.CrearUsuarioAsync(Alta("cuarto@galeria.test", RolSuperAdmin), e.Super);

        Assert.False(r.Success);
        Assert.Contains("máximo", r.Message);
        Assert.False(await e.Usuarios.ExistePorEmailAsync("cuarto@galeria.test"));
    }

    [Fact]
    public async Task UnSuperAdminEliminado_NoCuentaParaElTope_PeroAlReactivarloSiCuenta()
    {
        var e = new Entorno();
        e.NuevoUsuario(2, "dos@galeria.test", superAdmin: true);
        var baja = e.NuevoUsuario(3, "tres@galeria.test", superAdmin: true);
        baja.Estado = "Eliminado";
        var nuevo = e.NuevoUsuario(4, "cuatro@galeria.test");
        e.Empresas.Dar(4, 3);

        // Con el tercero eliminado hay lugar para un nuevo SuperAdmin…
        Assert.True((await e.Servicio.AsignarRolAUsuarioAsync(nuevo.UsuarioId, RolSuperAdmin, e.Super)).Success);

        // …y entonces el eliminado ya no puede volver: serían cuatro.
        var r = await e.Servicio.ActualizarEstadoUsuarioAsync(baja.UsuarioId, "Activo", e.Super);
        Assert.False(r.Success);
        Assert.Contains("máximo", r.Message);
    }

    [Fact]
    public async Task UnAdministradorDeGaleria_NoCreaNiDaElRolSuperAdmin()
    {
        var e = new Entorno();

        var crear = await e.Servicio.CrearUsuarioAsync(Alta("otro@galeria.test", RolSuperAdmin), e.Admin);
        var dar = await e.Servicio.AsignarRolAUsuarioAsync(20, RolSuperAdmin, e.Admin);

        Assert.False(crear.Success);
        Assert.Equal(CodigosApiResponse.SinAlcance, crear.Codigo);
        Assert.False(dar.Success);
        Assert.Equal(CodigosApiResponse.SinAlcance, dar.Codigo);
    }

    [Fact]
    public async Task NoSePuedeQuitarElRolAlUltimoSuperAdminActivo_NiDarloDeBaja_NiQuitarseloUnoMismo()
    {
        var e = new Entorno();
        var segundo = e.NuevoUsuario(2, "dos@galeria.test", superAdmin: true);

        // Con dos activos, uno se puede dar de baja…
        Assert.True((await e.Servicio.ActualizarEstadoUsuarioAsync(2, "Inactivo", e.Super)).Success);

        // …pero el que queda no: ni por estado ni quitándole el rol.
        var baja = await e.Servicio.ActualizarEstadoUsuarioAsync(1, "Inactivo", new ActorAccesos(2, true));
        var rol = await e.Servicio.RevocarRolDeUsuarioAsync(1, RolSuperAdmin, new ActorAccesos(2, true));
        Assert.False(baja.Success);
        Assert.False(rol.Success);
        Assert.Contains("al menos un SuperAdmin activo", baja.Message);

        // Y nadie se quita a sí mismo el rol.
        segundo.Estado = "Activo";
        var propio = await e.Servicio.RevocarRolDeUsuarioAsync(2, RolSuperAdmin, new ActorAccesos(2, true));
        Assert.False(propio.Success);
    }

    // ── Alcance de los administradores de galería ──────────────────────────────────────────────

    [Fact]
    public async Task UnAdministrador_SoloVeALosUsuariosDeSusGalerias_YANingunSuperAdmin()
    {
        var e = new Entorno();

        var r = await e.Servicio.ListarUsuariosAsync(e.Admin);

        Assert.True(r.Success);
        var ids = r.Data!.Select(u => u.UsuarioId).Order().ToList();
        Assert.Equal([10, 20], ids);

        var todos = await e.Servicio.ListarUsuariosAsync(e.Super);
        Assert.Equal(4, todos.Data!.Count);
    }

    [Fact]
    public async Task UnAdministrador_NoCambiaALosDeOtraGaleria_NiAUnSuperAdmin_NiASiMismo()
    {
        var e = new Entorno();

        var otraGaleria = await e.Servicio.ActualizarEstadoUsuarioAsync(30, "Inactivo", e.Admin);
        var superAdmin = await e.Servicio.ActualizarEstadoUsuarioAsync(1, "Inactivo", e.Admin);
        var propio = await e.Servicio.ActualizarEstadoUsuarioAsync(10, "Inactivo", e.Admin);

        Assert.Equal(CodigosApiResponse.SinAlcance, otraGaleria.Codigo);
        Assert.Equal(CodigosApiResponse.SinAlcance, superAdmin.Codigo);
        Assert.Equal(CodigosApiResponse.SinAlcance, propio.Codigo);
        Assert.Equal("Activo", e.Usuarios.Users[30].Estado);
    }

    [Fact]
    public async Task UnAdministrador_CreaUsuariosSoloEnSusGalerias()
    {
        var e = new Entorno();

        var suya = await e.Servicio.CrearUsuarioAsync(Alta("nueva@galeria.test", RolCobranzas, 3), e.Admin);
        var ajena = await e.Servicio.CrearUsuarioAsync(Alta("ajena@galeria.test", RolCobranzas, 4), e.Admin);

        Assert.True(suya.Success);
        Assert.False(ajena.Success);
        Assert.Equal(CodigosApiResponse.SinAlcance, ajena.Codigo);
    }

    [Fact]
    public async Task UnAdministrador_CambiaLasGaleriasSoloDeQuienTrabajaSoloEnLasSuyas()
    {
        var e = new Entorno();

        var r = await e.Servicio.ReemplazarGaleriasDeUsuarioAsync(20, [3], e.Admin);
        Assert.True(r.Success);

        var ajena = await e.Servicio.ReemplazarGaleriasDeUsuarioAsync(20, [3, 4], e.Admin);
        Assert.Equal(CodigosApiResponse.SinAlcance, ajena.Codigo);
        Assert.Equal([3], e.Empresas.UsuarioEmpresas[20].Order());
    }

    // ── S-29/S-30 (09/12/2026): quien trabaja también en otra galería lo administra el SuperAdmin ──────────────

    [Fact]
    public async Task UnAdministrador_NoTocaAQuienTambienTrabajaEnOtraGaleria()
    {
        var e = new Entorno();
        e.Empresas.Dar(20, 4); // la cobradora de la 3 también trabaja en la 4, que el administrador no administra

        // El rol sí: desde el 10/12 es por galería (S-30) y se cambia solo en la suya; ver las pruebas de abajo.
        var clave = await e.Servicio.RestablecerPasswordAsync(20, null, e.Admin);
        var estado = await e.Servicio.ActualizarEstadoUsuarioAsync(20, "Inactivo", e.Admin);
        var galerias = await e.Servicio.ReemplazarGaleriasDeUsuarioAsync(20, [], e.Admin);
        var quitar = await e.Servicio.RevocarGaleriaDeUsuarioAsync(20, 3, e.Admin);

        foreach (var r in new[] { estado, galerias, quitar })
        {
            Assert.Equal(CodigosApiResponse.SinAlcance, r.Codigo);
            Assert.Equal(ReglasAlcanceGalerias.MensajeOtraGaleria, r.Message);
        }
        Assert.Equal(CodigosApiResponse.SinAlcance, clave.Codigo);
        Assert.Null(clave.Data);
        Assert.DoesNotContain(20, e.Usuarios.PasswordsCambiadas);
        Assert.Equal("Activo", e.Usuarios.Users[20].Estado);
        Assert.Equal([3, 4], e.Empresas.UsuarioEmpresas[20].Order());
    }

    // ── S-30 de fondo (10/12/2026): el rol es de la persona en cada galería ─────────────────────────────────

    [Fact]
    public async Task UnAdministrador_CambiaElRolSoloEnSuGaleria_EnLaOtraConservaElQueTiene()
    {
        var e = new Entorno();
        e.Empresas.Dar(20, 4); // cobradora en la 3 y en la 4; el administrador solo administra la 3
        var admin = new ActorAccesos(10, EsSuperAdmin: false, EmpresaId: 3);

        var dar = await e.Servicio.AsignarRolAUsuarioAsync(20, RolAdmin, admin);
        var quitar = await e.Servicio.RevocarRolDeUsuarioAsync(20, RolCobranzas, admin);

        Assert.True(dar.Success, dar.Message);
        Assert.True(quitar.Success, quitar.Message);
        Assert.Equal([RolAdmin], e.Roles.IdsEn(20, 3));
        Assert.Equal([RolCobranzas], e.Roles.IdsEn(20, 4));
        Assert.Contains(e.Auditoria.Filas, a => a.Accion == "ACCESOS.USUARIO.ROL.ASIGNAR" && a.Detalle!.Contains("EmpresaId=3"));
    }

    [Fact]
    public async Task UnAdministrador_NoCambiaElRolDeQuienNoTrabajaEnSusGalerias()
    {
        var e = new Entorno();
        var admin = new ActorAccesos(10, EsSuperAdmin: false, EmpresaId: 3);

        var r = await e.Servicio.AsignarRolAUsuarioAsync(30, RolAdmin, admin); // la cobradora de la 4

        Assert.Equal(CodigosApiResponse.SinAlcance, r.Codigo);
        Assert.Equal([RolCobranzas], e.Roles.IdsEn(30, null));
    }

    [Fact]
    public async Task ConVariasGalerias_ElSuperAdminCambiaElRolEnLaGaleriaDondeEsta()
    {
        var e = new Entorno();
        e.Empresas.Dar(20, 4);

        var sinGaleria = await e.Servicio.AsignarRolAUsuarioAsync(20, RolAdmin, e.Super);
        Assert.False(sinGaleria.Success);
        Assert.Equal(ReglasAlcanceGalerias.MensajeElegirGaleria, sinGaleria.Message);

        var enLa4 = await e.Servicio.AsignarRolAUsuarioAsync(20, RolAdmin, new ActorAccesos(1, EsSuperAdmin: true, EmpresaId: 4));
        Assert.True(enLa4.Success, enLa4.Message);
        Assert.Contains(RolAdmin, e.Roles.IdsEn(20, 4));
        Assert.DoesNotContain(RolAdmin, e.Roles.IdsEn(20, 3));
    }

    [Fact]
    public async Task AlCrearUnUsuario_ElRolQuedaEnCadaGaleriaElegida()
    {
        var e = new Entorno();

        var r = await e.Servicio.CrearUsuarioAsync(Alta("nueva@galeria.test", RolCobranzas, 3, 4), e.Super);

        Assert.True(r.Success, r.Message);
        var id = r.Data!.UsuarioId;
        Assert.Empty(e.Roles.RolesDe.GetValueOrDefault(id) ?? []);
        Assert.Equal([(RolCobranzas, 3), (RolCobranzas, 4)], e.Roles.EnGaleria[id].OrderBy(p => p.Empresa));
    }

    [Fact]
    public async Task AlDarleOtraGaleria_TomaElRolQueTieneEnLaGaleriaDeQuienSeLaDa_YAlQuitarlaSeVaElRol()
    {
        var e = new Entorno();
        var super3 = new ActorAccesos(1, EsSuperAdmin: true, EmpresaId: 3);
        var alta = await e.Servicio.CrearUsuarioAsync(Alta("nueva@galeria.test", RolCobranzas, 3), super3);
        var id = alta.Data!.UsuarioId;

        var dar = await e.Servicio.AsignarGaleriaAUsuarioAsync(id, 4, super3);
        Assert.True(dar.Success, dar.Message);
        Assert.Equal([RolCobranzas], e.Roles.IdsEn(id, 4));

        var quitar = await e.Servicio.RevocarGaleriaDeUsuarioAsync(id, 3, super3);
        Assert.True(quitar.Success, quitar.Message);
        Assert.DoesNotContain(e.Roles.EnGaleria[id], p => p.Empresa == 3);
    }

    [Fact]
    public async Task LaListaMuestraElRolDeCadaPersonaEnLaGaleriaDondeSeTrabaja()
    {
        var e = new Entorno();
        e.Empresas.Dar(20, 4);
        e.Roles.RolesDe[20].Remove(RolCobranzas);
        e.Roles.DarEn(20, RolCobranzas, 3);
        e.Roles.DarEn(20, RolAdmin, 4);

        var en3 = await e.Servicio.ListarUsuariosAsync(new ActorAccesos(1, EsSuperAdmin: true, EmpresaId: 3));
        var en4 = await e.Servicio.ListarUsuariosAsync(new ActorAccesos(1, EsSuperAdmin: true, EmpresaId: 4));

        Assert.Equal(["Cobranzas"], en3.Data!.Single(u => u.UsuarioId == 20).Roles);
        Assert.Equal(["AdminGaleria"], en4.Data!.Single(u => u.UsuarioId == 20).Roles);
    }

    [Fact]
    public async Task ElSuperAdmin_SiAdministraAQuienTrabajaEnVariasGalerias()
    {
        var e = new Entorno();
        e.Empresas.Dar(20, 4);

        var clave = await e.Servicio.RestablecerPasswordAsync(20, null, e.Super);
        var estado = await e.Servicio.ActualizarEstadoUsuarioAsync(20, "Inactivo", e.Super);

        Assert.True(clave.Success);
        Assert.True(estado.Success);
    }

    [Fact]
    public async Task UnAdministradorDeVariasGalerias_AdministraAQuienTrabajaDentroDeEllas()
    {
        var e = new Entorno();
        e.Empresas.Dar(10, 4); // el administrador tiene la 3 y la 4
        e.Empresas.Dar(20, 4);

        var r = await e.Servicio.RestablecerPasswordAsync(20, null, e.Admin);

        Assert.True(r.Success);
    }

    [Fact]
    public async Task LaLista_MarcaAQuienAdministraElSuperAdmin_YSusGaleriasSeVenSoloLasPropias()
    {
        var e = new Entorno();
        e.Empresas.Dar(20, 4);

        var lista = await e.Servicio.ListarUsuariosAsync(e.Admin);
        var galerias = await e.Servicio.ListarGaleriasPorUsuarioAsync(20, e.Admin);

        Assert.True(lista.Data!.Single(u => u.UsuarioId == 20).LaAdministraSuperAdmin);
        Assert.False(lista.Data!.Single(u => u.UsuarioId == 10).LaAdministraSuperAdmin);
        Assert.True(galerias.Success);
        Assert.Equal([3], galerias.Data!.Select(g => g.EmpresaId));
        Assert.All((await e.Servicio.ListarUsuariosAsync(e.Super)).Data!, u => Assert.False(u.LaAdministraSuperAdmin));
    }

    // ── S-33 (10/12/2026): el administrador de la galería ve el historial de accesos de su personal ─────────────────

    [Fact]
    public async Task ElHistorialDeUnaPersona_LoVeElAdministradorDeSuGaleria_ConQuienLoHizo()
    {
        var e = new Entorno();
        e.Empresas.Dar(20, 4); // también trabaja en la 4: el SuperAdmin le cambia la clave
        await e.Servicio.RestablecerPasswordAsync(20, null, e.Super);

        var historial = await e.Servicio.ListarHistorialDeUsuarioAsync(20, e.Admin);

        Assert.True(historial.Success);
        var fila = Assert.Single(historial.Data!);
        Assert.Equal("ACCESOS.USUARIO.PASSWORD.RESTABLECER", fila.Accion);
        Assert.Equal(1, fila.ActorUsuarioId);
        Assert.Contains("super@galeria.test", fila.ActorNombre);
    }

    [Fact]
    public async Task ElHistorialDeAlguienDeOtraGaleria_NoLoVeElAdministrador()
    {
        var e = new Entorno();

        var ajeno = await e.Servicio.ListarHistorialDeUsuarioAsync(30, e.Admin);

        Assert.Equal(CodigosApiResponse.SinAlcance, ajeno.Codigo);
    }

    [Theory]
    [InlineData(new[] { 3 }, new[] { 3 }, true)]
    [InlineData(new[] { 3, 4 }, new[] { 3 }, true)]
    [InlineData(new[] { 3 }, new[] { 3, 4 }, false)]
    [InlineData(new[] { 3 }, new[] { 4 }, false)]
    [InlineData(new[] { 3 }, new int[0], false)]
    public void LaRegla_TodasLasGaleriasDeLaPersonaDentroDeLasDelAdministrador(int[] admin, int[] persona, bool puede)
        => Assert.Equal(puede, ReglasAlcanceGalerias.PuedeAdministrar(admin, persona));

    [Fact]
    public async Task LosRolesAsignables_NoIncluyenSuperAdminParaUnAdministrador_NiLosArchivados()
    {
        var e = new Entorno();

        var admin = await e.Servicio.ListarRolesAsignablesAsync(e.Admin);
        var super = await e.Servicio.ListarRolesAsignablesAsync(e.Super);

        Assert.DoesNotContain(admin.Data!, r => r.Name == "SuperAdmin");
        Assert.DoesNotContain(admin.Data!, r => r.Name == "Moderador");
        Assert.Contains(super.Data!, r => r.Name == "SuperAdmin");
        Assert.DoesNotContain(super.Data!, r => r.Name == "Moderador");
    }

    [Fact]
    public async Task LasGaleriasQueSeOfrecen_SonTodasParaElSuperAdmin_YLasPropiasParaElAdministrador()
    {
        var e = new Entorno();

        Assert.Equal([3, 4], (await e.Servicio.ListarEmpresasActivasAsync(e.Super)).Data!.Select(g => g.EmpresaId).Order());
        Assert.Equal([3], (await e.Servicio.ListarEmpresasActivasAsync(e.Admin)).Data!.Select(g => g.EmpresaId));
    }

    [Fact]
    public async Task LaMatrizDeLosRoles_SoloLaCambiaUnSuperAdmin()
    {
        var e = new Entorno();

        var r = await e.Servicio.ReemplazarModulosPorRolAsync(RolCobranzas, [30], e.Admin);

        Assert.Equal(CodigosApiResponse.SinAlcance, r.Codigo);
    }

    // ── M-10 y S-19: la clave la pone solo la administración ───────────────────────────────────

    [Fact]
    public async Task RestablecerLaClave_GeneraUnaTemporal_LaDevuelveUnaVez_YCierraSusSesiones()
    {
        var e = new Entorno();
        var abierta = e.AbrirSesion(20);

        var r = await e.Servicio.RestablecerPasswordAsync(20, null, e.Admin);

        Assert.True(r.Success);
        Assert.NotNull(r.Data!.PasswordTemporal);
        Assert.Equal(11, r.Data.PasswordTemporal!.Length);
        Assert.Contains(20, e.Usuarios.PasswordsCambiadas);
        Assert.Equal(MotivosCierreSesion.Clave, e.SesionesBase.Sesiones[abierta.SesionId].MotivoCierre);
        Assert.Contains(e.Auditoria.Filas, f => f.Accion == "ACCESOS.USUARIO.PASSWORD.RESTABLECER" && f.EntidadId == "20");
    }

    [Fact]
    public async Task UnAdministrador_NoRestableceLaClaveDeUnSuperAdmin_NiLaSuya()
    {
        var e = new Entorno();

        var superAdmin = await e.Servicio.RestablecerPasswordAsync(1, null, e.Admin);
        var propia = await e.Servicio.RestablecerPasswordAsync(10, null, e.Admin);

        Assert.Equal(CodigosApiResponse.SinAlcance, superAdmin.Codigo);
        Assert.Equal(CodigosApiResponse.SinAlcance, propia.Codigo);
        Assert.Empty(e.Usuarios.PasswordsCambiadas);
    }

    [Fact]
    public async Task UnaClaveEscritaPorLaAdministracion_DebeTenerAlMenosOchoCaracteres()
    {
        var e = new Entorno();

        var corta = await e.Servicio.RestablecerPasswordAsync(20, "corta", e.Super);
        var buena = await e.Servicio.RestablecerPasswordAsync(20, "una-clave-larga", e.Super);

        Assert.False(corta.Success);
        Assert.True(buena.Success);
        Assert.Null(buena.Data!.PasswordTemporal);
    }

    // ── S-11: los cambios cierran las sesiones de esa persona ──────────────────────────────────

    [Fact]
    public async Task DarDeBajaAUnUsuario_CierraSusSesiones()
    {
        var e = new Entorno();
        var sesion = e.AbrirSesion(20);

        await e.Servicio.ActualizarEstadoUsuarioAsync(20, "Inactivo", e.Super);

        Assert.Equal(MotivosCierreSesion.Estado, e.SesionesBase.Sesiones[sesion.SesionId].MotivoCierre);
    }

    [Fact]
    public async Task CambiarElRol_LasGaleriasOLaMatriz_CierranLasSesionesAfectadas()
    {
        var e = new Entorno();
        var deCobranzas = e.AbrirSesion(20);
        var deOtro = e.AbrirSesion(30);
        var deLaAdmin = e.AbrirSesion(10);

        // La matriz del rol Cobranzas: salen las sesiones de las dos cobradoras, no la del administrador.
        await e.Servicio.ReemplazarModulosPorRolAsync(RolCobranzas, [30], e.Super);
        Assert.Equal(MotivosCierreSesion.Permisos, e.SesionesBase.Sesiones[deCobranzas.SesionId].MotivoCierre);
        Assert.Equal(MotivosCierreSesion.Permisos, e.SesionesBase.Sesiones[deOtro.SesionId].MotivoCierre);
        Assert.Null(e.SesionesBase.Sesiones[deLaAdmin.SesionId].CerradaEnUtc);

        // Un rol nuevo y una galería nueva para la administradora: la sesión de ella también cierra.
        var nueva = e.AbrirSesion(20);
        await e.Servicio.AsignarRolAUsuarioAsync(20, RolAdmin, e.Super);
        Assert.NotNull(e.SesionesBase.Sesiones[nueva.SesionId].CerradaEnUtc);

        var otra = e.AbrirSesion(20);
        await e.Servicio.AsignarGaleriaAUsuarioAsync(20, 4, e.Super);
        Assert.NotNull(e.SesionesBase.Sesiones[otra.SesionId].CerradaEnUtc);
    }

    [Fact]
    public async Task ElCambioNoLeCierraLaSesionDesdeLaQueActuaElAdministrador()
    {
        var e = new Entorno();
        var propia = e.AbrirSesion(1);
        var actor = new ActorAccesos(1, true, propia.SesionId);
        e.AbrirSesion(20);

        // Un SuperAdmin cambia la matriz de un rol que él también tiene (ejemplo): su sesión se conserva.
        e.Roles.Dar(1, RolCobranzas);
        await e.Servicio.ReemplazarModulosPorRolAsync(RolCobranzas, [30], actor);

        Assert.Null(e.SesionesBase.Sesiones[propia.SesionId].CerradaEnUtc);
    }

    [Fact]
    public async Task CerrarLasSesionesDeUnaPersona_LoPuedeUnAdministradorConLosSuyos()
    {
        var e = new Entorno();
        var cobradora = e.AbrirSesion(20);
        var ajena = e.AbrirSesion(30);

        var suya = await e.Servicio.CerrarSesionesDeUsuarioAsync(20, e.Admin);
        var deOtraGaleria = await e.Servicio.CerrarSesionesDeUsuarioAsync(30, e.Admin);

        Assert.True(suya.Success);
        Assert.NotNull(e.SesionesBase.Sesiones[cobradora.SesionId].CerradaEnUtc);
        Assert.Equal(CodigosApiResponse.SinAlcance, deOtraGaleria.Codigo);
        Assert.Null(e.SesionesBase.Sesiones[ajena.SesionId].CerradaEnUtc);
    }

    // ── Cuentas bloqueadas ─────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task SoloUnSuperAdminDesbloquea_YElAvisoQuedaAtendido()
    {
        var e = new Entorno();
        e.Bloqueos.Estados[20] = new EstadoBloqueo(0, null, 2, true, DateTimeOffset.UtcNow);
        await e.Avisos.CrearAsync(AvisoSeguridad.TipoCuentaBloqueada, 20, "Cuenta bloqueada", null);

        var admin = await e.Servicio.DesbloquearUsuarioAsync(20, e.Admin);
        Assert.Equal(CodigosApiResponse.SinAlcance, admin.Codigo);
        Assert.True(e.Bloqueos.De(20).CuentaBloqueada);

        var super = await e.Servicio.DesbloquearUsuarioAsync(20, e.Super);
        Assert.True(super.Success);
        Assert.False(e.Bloqueos.De(20).HayAlgoQueReiniciar);
        Assert.Empty((await e.Servicio.ListarAvisosAsync()).Data!);
        Assert.Contains(e.Auditoria.Filas, f => f.Accion == "ACCESOS.USUARIO.DESBLOQUEAR" && f.EntidadId == "20");
    }

    [Fact]
    public async Task LaLista_MuestraQuienEstaBloqueado()
    {
        var e = new Entorno();
        e.Bloqueos.Estados[20] = new EstadoBloqueo(0, null, 2, true, DateTimeOffset.UtcNow);
        e.Bloqueos.Estados[10] = new EstadoBloqueo(0, DateTimeOffset.UtcNow.AddMinutes(4), 1, false, DateTimeOffset.UtcNow);

        var r = await e.Servicio.ListarUsuariosAsync(e.Super);

        var cobradora = r.Data!.Single(u => u.UsuarioId == 20);
        var admin = r.Data!.Single(u => u.UsuarioId == 10);
        Assert.True(cobradora.Bloqueada);
        Assert.False(admin.Bloqueada);
        Assert.NotNull(admin.BloqueadaHasta);
    }

    [Fact]
    public async Task LasSesionesAbiertas_SeListanYSoloUnSuperAdminLasCierra()
    {
        var e = new Entorno();
        var sesion = e.AbrirSesion(20);

        var lista = await e.Servicio.ListarSesionesAsync();
        var deAdmin = await e.Servicio.CerrarSesionAsync(sesion.SesionId, e.Admin);
        var deSuper = await e.Servicio.CerrarSesionAsync(sesion.SesionId, e.Super);

        Assert.Single(lista.Data!);
        Assert.Equal(CodigosApiResponse.SinAlcance, deAdmin.Codigo);
        Assert.True(deSuper.Success);
        Assert.Equal(MotivosCierreSesion.Administrador, e.SesionesBase.Sesiones[sesion.SesionId].MotivoCierre);
    }

    // Galería compartida por todos (por ejemplo, una de práctica donde cada uno es AdminGaleria): ser administrador ahí no
    // da alcance sobre la gente de las galerías donde se tiene otro rol.
    private static Entorno ConGaleriaDePracticaParaTodos()
    {
        var e = new Entorno();
        e.Empresas.Agregar(5);
        e.Usuarios.Agregar(40, "cajero3@galeria.test");
        e.Empresas.Dar(40, 3);
        e.Roles.DarEn(40, RolCobranzas, 3);
        foreach (var id in new[] { 10, 20, 40 })
        {
            e.Empresas.Dar(id, 5);
            e.Roles.DarEn(id, RolAdmin, 5);
        }

        return e;
    }

    [Fact]
    public async Task QuienSoloEsAdministradorEnLaGaleriaDePractica_NoAdministraALaGenteDeSuOtraGaleria()
    {
        var e = ConGaleriaDePracticaParaTodos();
        var cajeroEnPractica = new ActorAccesos(40, EsSuperAdmin: false, EmpresaId: 5);

        var claveDelAdmin = await e.Servicio.RestablecerPasswordAsync(10, null, cajeroEnPractica);
        var estadoDelAdmin = await e.Servicio.ActualizarEstadoUsuarioAsync(10, "Inactivo", cajeroEnPractica);
        var claveDeLaCobradora = await e.Servicio.RestablecerPasswordAsync(20, null, cajeroEnPractica);
        var darleLa3 = await e.Servicio.AsignarGaleriaAUsuarioAsync(20, 3, cajeroEnPractica);

        Assert.False(claveDelAdmin.Success);
        Assert.False(estadoDelAdmin.Success);
        Assert.False(claveDeLaCobradora.Success);
        Assert.False(darleLa3.Success);
        Assert.Equal([5], (await e.Servicio.ListarEmpresasActivasAsync(cajeroEnPractica)).Data!.Select(g => g.EmpresaId));
    }

    [Fact]
    public async Task ElAdministradorDeSuGaleria_SigueAdministrandoASuGenteAunqueTodosTenganLaDePractica()
    {
        var e = ConGaleriaDePracticaParaTodos();
        var adminEn3 = new ActorAccesos(10, EsSuperAdmin: false, EmpresaId: 3);

        var clave = await e.Servicio.RestablecerPasswordAsync(20, null, adminEn3);
        var estado = await e.Servicio.ActualizarEstadoUsuarioAsync(40, "Inactivo", adminEn3);

        Assert.True(clave.Success);
        Assert.True(estado.Success);
    }
}
