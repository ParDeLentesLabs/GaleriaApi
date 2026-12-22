using GaleriaApi.Application.Interfaces.Security;
using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Tests;

/// <summary>Un reloj que se mueve cuando la prueba lo manda.</summary>
internal sealed class RelojDePrueba : TimeProvider
{
    public DateTimeOffset Ahora { get; set; } = new(2026, 10, 4, 15, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Ahora;
    public void Avanzar(TimeSpan tiempo) => Ahora += tiempo;
}

/// <summary>Bloqueo por intentos fallidos en memoria, con la versión de la fila como la base de verdad.</summary>
internal sealed class BloqueosEnMemoria : IBloqueoIngresoRepository
{
    public Dictionary<int, EstadoBloqueo> Estados { get; } = [];
    private readonly Dictionary<int, int> _versiones = [];
    public int IngresosRegistrados { get; private set; }

    public EstadoBloqueo De(int usuarioId) => Estados.TryGetValue(usuarioId, out var e) ? e : EstadoBloqueo.Limpio;

    public Task<BloqueoGuardado?> ObtenerAsync(int usuarioId)
        => Task.FromResult<BloqueoGuardado?>(new BloqueoGuardado(De(usuarioId), BitConverter.GetBytes(_versiones.GetValueOrDefault(usuarioId))));

    public Task<bool> GuardarAsync(int usuarioId, EstadoBloqueo nuevo, byte[] version)
    {
        if (BitConverter.ToInt32(version) != _versiones.GetValueOrDefault(usuarioId)) return Task.FromResult(false);
        Estados[usuarioId] = nuevo;
        _versiones[usuarioId] = _versiones.GetValueOrDefault(usuarioId) + 1;
        return Task.FromResult(true);
    }

    public Task<bool> ReiniciarAsync(int usuarioId)
    {
        var habia = De(usuarioId).HayAlgoQueReiniciar;
        Estados[usuarioId] = EstadoBloqueo.Limpio;
        _versiones[usuarioId] = _versiones.GetValueOrDefault(usuarioId) + 1;
        return Task.FromResult(habia);
    }

    public Task<Dictionary<int, InfoSeguridadUsuario>> ListarAsync()
        => Task.FromResult(Estados.ToDictionary(par => par.Key, par => new InfoSeguridadUsuario(par.Value, null)));

    public Task RegistrarIngresoAsync(int usuarioId)
    {
        IngresosRegistrados++;
        return Task.CompletedTask;
    }
}

internal sealed class SesionesEnMemoria : ISesionUsuarioRepository
{
    public Dictionary<Guid, SesionUsuario> Sesiones { get; } = [];
    public int Toques { get; private set; }

    public Task CrearAsync(SesionUsuario sesion)
    {
        Sesiones[sesion.SesionId] = sesion;
        return Task.CompletedTask;
    }

    // Se devuelve una copia: la base no comparte objetos con la caché.
    public Task<SesionUsuario?> ObtenerAsync(Guid sesionId)
        => SinBase
            ? throw new InvalidOperationException("La base no responde (prueba).")
            : Task.FromResult(Sesiones.TryGetValue(sesionId, out var s) ? Copiar(s) : null);

    /// <summary>Simula la base caída: leer una sesión falla.</summary>
    public bool SinBase { get; set; }

    public Task TocarAsync(Guid sesionId, DateTime ahoraUtc)
    {
        Toques++;
        if (Sesiones.TryGetValue(sesionId, out var s) && s.CerradaEnUtc is null) s.UltimaActividadUtc = ahoraUtc;
        return Task.CompletedTask;
    }

    public Task CambiarGaleriaAsync(Guid sesionId, int empresaId)
    {
        if (Sesiones.TryGetValue(sesionId, out var s)) s.EmpresaId = empresaId;
        return Task.CompletedTask;
    }

    public Task<bool> CerrarAsync(Guid sesionId, string motivo, DateTime ahoraUtc)
    {
        if (!Sesiones.TryGetValue(sesionId, out var s) || s.CerradaEnUtc is not null) return Task.FromResult(false);
        s.CerradaEnUtc = ahoraUtc;
        s.MotivoCierre = motivo;
        return Task.FromResult(true);
    }

    public Task<int> CerrarDeUsuariosAsync(IReadOnlyCollection<int> usuarioIds, string motivo, DateTime ahoraUtc, Guid? excepto)
    {
        var cerradas = 0;
        foreach (var s in Sesiones.Values.Where(s => s.CerradaEnUtc is null && usuarioIds.Contains(s.UsuarioId) && s.SesionId != excepto))
        {
            s.CerradaEnUtc = ahoraUtc;
            s.MotivoCierre = motivo;
            cerradas++;
        }

        return Task.FromResult(cerradas);
    }

    public Task<List<SesionActiva>> ListarActivasAsync(DateTime ahoraUtc, TimeSpan inactividad)
        => Task.FromResult(Sesiones.Values
            .Where(s => s.CerradaEnUtc is null && s.ExpiraEnUtc > ahoraUtc && s.UltimaActividadUtc > ahoraUtc - inactividad)
            .Select(s => new SesionActiva { Sesion = s, Email = $"u{s.UsuarioId}@galeria.test", Nombre = $"Usuario {s.UsuarioId}" })
            .ToList());

    public IEnumerable<SesionUsuario> Abiertas(int usuarioId) => Sesiones.Values.Where(s => s.UsuarioId == usuarioId && s.CerradaEnUtc is null);

    private static SesionUsuario Copiar(SesionUsuario s) => new()
    {
        SesionId = s.SesionId,
        UsuarioId = s.UsuarioId,
        EmpresaId = s.EmpresaId,
        InicioUtc = s.InicioUtc,
        UltimaActividadUtc = s.UltimaActividadUtc,
        ExpiraEnUtc = s.ExpiraEnUtc,
        CerradaEnUtc = s.CerradaEnUtc,
        MotivoCierre = s.MotivoCierre,
        Ip = s.Ip,
        Navegador = s.Navegador,
    };
}

internal sealed class AvisosEnMemoria : IAvisoSeguridadRepository
{
    public List<AvisoSeguridad> Avisos { get; } = [];

    public Task CrearAsync(string tipo, int? usuarioId, string titulo, string? detalle)
    {
        Avisos.Add(new AvisoSeguridad
        {
            AvisoSeguridadId = Avisos.Count + 1,
            Tipo = tipo,
            UsuarioId = usuarioId,
            Titulo = titulo,
            Detalle = detalle,
            FechaUtc = DateTime.UtcNow,
        });
        return Task.CompletedTask;
    }

    public Task<List<AvisoSeguridad>> ListarPendientesAsync(int tomar)
        => Task.FromResult(Avisos.Where(a => !a.Atendido).Take(tomar).ToList());

    public Task<bool> AtenderAsync(int avisoId, int? atendidoPor)
    {
        var aviso = Avisos.FirstOrDefault(a => a.AvisoSeguridadId == avisoId && !a.Atendido);
        if (aviso is null) return Task.FromResult(false);
        aviso.Atendido = true;
        aviso.AtendidoPor = atendidoPor;
        return Task.FromResult(true);
    }

    public Task<int> AtenderDeUsuarioAsync(int usuarioId, string tipo, int? atendidoPor)
    {
        var abiertos = Avisos.Where(a => a.UsuarioId == usuarioId && a.Tipo == tipo && !a.Atendido).ToList();
        abiertos.ForEach(a => { a.Atendido = true; a.AtendidoPor = atendidoPor; });
        return Task.FromResult(abiertos.Count);
    }
}

internal sealed class UsuariosEnMemoria : IUsuarioRepository
{
    public Dictionary<int, Usuario> Users { get; } = [];
    public List<int> PasswordsCambiadas { get; } = [];

    public Usuario Agregar(int id, string email, string estado = "Activo", bool superAdmin = false, bool protegido = false)
    {
        var usuario = new Usuario
        {
            UsuarioId = id,
            Nombre = $"Usuario {id}",
            Email = email,
            EmailNormalizado = email.ToUpperInvariant(),
            Estado = estado,
            IsSuperAdmin = superAdmin,
            IsProtectedSystemUser = protegido,
            PasswordHash = [1],
            PasswordSalt = [2],
            Iteraciones = 1,
        };
        Users[id] = usuario;
        return usuario;
    }

    public Task<Usuario?> ObtenerPorEmailONombreUsuarioAsync(string? emailNormalizado, string? nombreUsuario)
        => Task.FromResult(Users.Values.FirstOrDefault(u =>
            string.Equals(u.Email, emailNormalizado, StringComparison.OrdinalIgnoreCase)
            || (u.NombreUsuario is not null && u.NombreUsuario == nombreUsuario)));

    public Task<Usuario?> ObtenerPorIdAsync(int usuarioId) => Task.FromResult(Users.GetValueOrDefault(usuarioId));

    public Task<bool> ActualizarEstadoAsync(int usuarioId, string estado)
    {
        if (!Users.TryGetValue(usuarioId, out var u)) return Task.FromResult(false);
        u.Estado = estado;
        return Task.FromResult(true);
    }

    public Task<bool> ActualizarPasswordAsync(int usuarioId, byte[] passwordHash, byte[] passwordSalt, string hashAlgorithm, int iteraciones)
    {
        PasswordsCambiadas.Add(usuarioId);
        return Task.FromResult(true);
    }

    public Task<(byte[] Hash, byte[] Salt, int Iteraciones)?> ObtenerCredencialesAsync(int usuarioId)
        => Task.FromResult<(byte[], byte[], int)?>(null);

    public Task<bool> ExistePorEmailAsync(string email)
        => Task.FromResult(Users.Values.Any(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)));

    public Task<bool> ExisteOtroConEmailAsync(int usuarioId, string emailNormalizado)
        => Task.FromResult(Users.Values.Any(u => u.UsuarioId != usuarioId && u.EmailNormalizado == emailNormalizado));

    public Task<int> InsertarUsuarioAsync(string nombre, string? apellido, string email, string emailNormalizado, string? nombreUsuario, byte[] passwordHash, byte[] passwordSalt, string hashAlgorithm, int iteraciones)
    {
        var id = Users.Keys.DefaultIfEmpty(0).Max() + 1;
        Agregar(id, email).Nombre = nombre;
        return Task.FromResult(id);
    }

    public Task<int> ActualizarAsync(int usuarioId, string nombre, string? apellido, string email, string? nombreUsuario, string? telefono, string? estado)
    {
        if (Users.TryGetValue(usuarioId, out var u))
        {
            u.Nombre = nombre;
            u.Email = email;
            u.EmailNormalizado = email.ToUpperInvariant();
            u.Telefono = telefono;
        }

        return Task.FromResult(1);
    }

    public Task<List<Usuario>> ListarAsync() => Task.FromResult(Users.Values.ToList());
}

internal sealed class RolesEnMemoria : IRolRepository
{
    public Dictionary<int, Rol> Roles { get; } = [];

    /// <summary>Los roles que valen en todas las galerías de la persona (EmpresaId NULL).</summary>
    public Dictionary<int, HashSet<int>> RolesDe { get; } = [];

    /// <summary>S-30: los roles dados para una galería: (rol, galería).</summary>
    public Dictionary<int, HashSet<(int Rol, int Empresa)>> EnGaleria { get; } = [];

    public Rol Agregar(int id, string nombre, bool activo = true)
    {
        var rol = new Rol { RoleId = id, Name = nombre, Activo = activo };
        Roles[id] = rol;
        return rol;
    }

    public void Dar(int usuarioId, int rolId)
    {
        if (!RolesDe.TryGetValue(usuarioId, out var roles)) RolesDe[usuarioId] = roles = [];
        roles.Add(rolId);
    }

    public void DarEn(int usuarioId, int rolId, int empresaId)
    {
        if (!EnGaleria.TryGetValue(usuarioId, out var pares)) EnGaleria[usuarioId] = pares = [];
        pares.Add((rolId, empresaId));
    }

    private HashSet<int> Generales(int usuarioId) => RolesDe.GetValueOrDefault(usuarioId) ?? [];
    private HashSet<(int Rol, int Empresa)> PorGaleria(int usuarioId) => EnGaleria.GetValueOrDefault(usuarioId) ?? [];

    /// <summary>Los ids de los roles que tiene en esa galería (null = en cualquiera).</summary>
    public List<int> IdsEn(int usuarioId, int? empresaId) => Generales(usuarioId)
        .Concat(PorGaleria(usuarioId).Where(p => empresaId is null || p.Empresa == empresaId).Select(p => p.Rol))
        .Distinct().ToList();

    public Task<List<Rol>> ListarAsync() => Task.FromResult(Roles.Values.ToList());
    public Task<Rol?> ObtenerPorIdAsync(int rolId) => Task.FromResult(Roles.GetValueOrDefault(rolId));

    public Task<List<Rol>> ListarPorUsuarioAsync(int usuarioId) => ListarPorUsuarioEnGaleriaAsync(usuarioId, null);

    public Task<List<Rol>> ListarPorUsuarioEnGaleriaAsync(int usuarioId, int? empresaId)
        => Task.FromResult(IdsEn(usuarioId, empresaId).Select(id => Roles[id]).ToList());

    public Task AsignarRolAUsuarioAsync(int usuarioId, int rolId)
    {
        Dar(usuarioId, rolId);
        return Task.CompletedTask;
    }

    public Task AsignarRolEnGaleriaAsync(int usuarioId, int rolId, int? empresaId)
    {
        if (empresaId is null)
        {
            PorGaleria(usuarioId).RemoveWhere(p => p.Rol == rolId);
            Dar(usuarioId, rolId);
        }
        else if (!Generales(usuarioId).Contains(rolId))
        {
            DarEn(usuarioId, rolId, empresaId.Value);
        }

        return Task.CompletedTask;
    }

    public Task<bool> RevocarRolEnGaleriaAsync(int usuarioId, int rolId, int empresaId, IReadOnlyCollection<int> otrasGalerias)
    {
        var quitado = false;
        if (Generales(usuarioId).Remove(rolId))
        {
            quitado = true;
            foreach (var otra in otrasGalerias.Where(o => o != empresaId)) DarEn(usuarioId, rolId, otra);
        }

        quitado |= PorGaleria(usuarioId).Remove((rolId, empresaId));
        return Task.FromResult(quitado);
    }

    public Task AjustarRolesAGaleriasAsync(int usuarioId, IReadOnlyCollection<int> galerias, int? copiarDe)
    {
        var pares = PorGaleria(usuarioId);
        pares.RemoveWhere(p => !galerias.Contains(p.Empresa));
        if (Generales(usuarioId).Count > 0) return Task.CompletedTask;

        int? modelo = copiarDe is int c && pares.Any(p => p.Empresa == c)
            ? c
            : galerias.Where(g => pares.Any(p => p.Empresa == g)).Select(g => (int?)g).FirstOrDefault();
        if (modelo is null) return Task.CompletedTask;

        var delModelo = pares.Where(p => p.Empresa == modelo).Select(p => p.Rol).ToList();
        foreach (var g in galerias.Where(g => !pares.Any(p => p.Empresa == g)).ToList())
        {
            foreach (var rol in delModelo) DarEn(usuarioId, rol, g);
        }

        return Task.CompletedTask;
    }

    public Task<List<(int? EmpresaId, string Rol)>> ListarRolesPorGaleriaAsync(int usuarioId)
        => Task.FromResult(Generales(usuarioId).Select(r => ((int?)null, Roles[r].Name))
            .Concat(PorGaleria(usuarioId).Select(p => ((int?)p.Empresa, Roles[p.Rol].Name))).ToList());

    public Task<Dictionary<int, List<string>>> ListarRolesDeTodosAsync() => ListarRolesDeTodosEnGaleriaAsync(null);

    public Task<Dictionary<int, List<string>>> ListarRolesDeTodosEnGaleriaAsync(int? empresaId)
        => Task.FromResult(RolesDe.Keys.Concat(EnGaleria.Keys).Distinct()
            .ToDictionary(id => id, id => IdsEn(id, empresaId).Select(r => Roles[r].Name).ToList()));

    public Task<bool> EsSoloLecturaAsync(int usuarioId) => Task.FromResult(false);

    public Task<bool> RevocarRolDeUsuarioAsync(int usuarioId, int rolId)
    {
        var general = RolesDe.TryGetValue(usuarioId, out var roles) && roles.Remove(rolId);
        var porGaleria = PorGaleria(usuarioId).RemoveWhere(p => p.Rol == rolId) > 0;
        return Task.FromResult(general || porGaleria);
    }
}

internal sealed class EmpresasEnMemoria : IEmpresaRepository
{
    public Dictionary<int, Empresa> Empresas { get; } = [];
    public Dictionary<int, HashSet<int>> UsuarioEmpresas { get; } = [];

    public void Agregar(int id, bool activa = true) => Empresas[id] = new Empresa { EmpresaId = id, RazonSocial = $"Galería {id}", Activo = activa };

    public void Dar(int usuarioId, params int[] empresaIds)
    {
        if (!UsuarioEmpresas.TryGetValue(usuarioId, out var propias)) UsuarioEmpresas[usuarioId] = propias = [];
        foreach (var id in empresaIds) propias.Add(id);
    }

    // Como la base: por el orden fijado y, sin orden, al final (aquí en el orden en que se agregaron).
    public Task<List<Empresa>> ListarActivasAsync()
        => Task.FromResult(Empresas.Values.Where(e => e.Activo).OrderBy(e => e.Orden ?? int.MaxValue).ToList());

    public Task<List<Empresa>> ListarPorUsuarioAsync(int usuarioId)
        => Task.FromResult((UsuarioEmpresas.GetValueOrDefault(usuarioId) ?? []).Where(Empresas.ContainsKey).Select(id => Empresas[id]).ToList());

    public Task<Empresa?> ObtenerPorIdAsync(int empresaId) => Task.FromResult(Empresas.GetValueOrDefault(empresaId));

    public Task<bool> UsuarioTieneAccesoAsync(int usuarioId, int empresaId)
        => Task.FromResult(UsuarioEmpresas.TryGetValue(usuarioId, out var ids) && ids.Contains(empresaId));

    public Task<bool> AsignarUsuarioAEmpresaAsync(int usuarioId, int empresaId)
    {
        Dar(usuarioId, empresaId);
        return Task.FromResult(true);
    }

    public Task<bool> RevocarUsuarioDeEmpresaAsync(int usuarioId, int empresaId)
        => Task.FromResult(UsuarioEmpresas.TryGetValue(usuarioId, out var ids) && ids.Remove(empresaId));

    public Task ReemplazarEmpresasDeUsuarioAsync(int usuarioId, IReadOnlyCollection<int> empresaIds)
    {
        UsuarioEmpresas[usuarioId] = empresaIds.ToHashSet();
        return Task.CompletedTask;
    }
}

internal sealed class ModulosEnMemoria : IModuloRepository
{
    public List<Modulo> Catalogo { get; } = [];
    public Task<List<Modulo>> ListarCatalogoAsync() => Task.FromResult(Catalogo.ToList());
    public Task<List<Modulo>> ListarPorRoleAsync(int roleId) => Task.FromResult(new List<Modulo>());
    public Task<List<Modulo>> ListarPorUsuarioAsync(int usuarioId) => Task.FromResult(new List<Modulo>());
    public Task<List<int>> ListarModuloIdsPorRolAsync(int roleId) => Task.FromResult(new List<int>());
    public Task<Dictionary<int, List<int>>> ListarModuloIdsDeTodosLosRolesAsync() => Task.FromResult(new Dictionary<int, List<int>>());
    public Task ReemplazarModulosPorRolAsync(int roleId, IReadOnlyCollection<int> moduloIds) => Task.CompletedTask;
}

internal sealed class AuditoriaEnMemoria : IAuditoriaSeguridadRepository
{
    public List<(int? Actor, string Accion, string? EntidadId, string? Detalle)> Filas { get; } = [];

    public Task RegistrarAsync(int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle)
    {
        Filas.Add((actorUsuarioId, accion, entidadId, detalle));
        return Task.CompletedTask;
    }

    public Task<List<(long id, int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle, DateTime fechaUtc)>>
        ListarAsync(int? actorUsuarioId = null, string? accion = null, DateTime? desdeUtc = null, DateTime? hastaUtc = null, int take = 100)
        => Task.FromResult(new List<(long, int?, string, string, string?, string?, DateTime)>());

    public Task<List<(long id, int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle, DateTime fechaUtc)>>
        ListarDeEntidadAsync(string entidad, string entidadId, int take = 100)
        => Task.FromResult(Filas
            .Where(f => f.EntidadId == entidadId)
            .Select((f, i) => ((long)i + 1, f.Actor, f.Accion, entidad, f.EntidadId, f.Detalle, DateTime.UtcNow))
            .Reverse()
            .ToList());
}

/// <summary>La clave correcta es una sola; cuenta cuántas veces se verificó una clave.</summary>
internal sealed class HasherDePrueba : IPasswordHasher
{
    public const string ClaveCorrecta = "Clave-correcta-1";
    public int Verificaciones { get; private set; }

    public (byte[] hash, byte[] salt, string algorithm, int iterations) HashPassword(string password) => ([1], [2], "PBKDF2", 1);

    public bool VerifyPassword(string password, byte[] storedHash, byte[] storedSalt, int iterations)
    {
        Verificaciones++;
        return password == ClaveCorrecta;
    }
}

internal sealed class TokensDePrueba : IJwtTokenGenerator
{
    public Guid? UltimaSesion { get; private set; }
    public DateTime? UltimoVencimiento { get; private set; }

    public (string token, DateTime expiration) GeneratePreAuthToken(Usuario usuario) => ("pre", DateTime.UtcNow.AddMinutes(5));
    public (string token, DateTime expiration) GenerateToken(Usuario usuario, List<string> roles) => ("access", DateTime.UtcNow.AddHours(12));

    public (string token, DateTime expiration) GenerateToken(
        Usuario usuario, List<string> roles, int? empresaId, string? empresaNombre, bool soloLectura = false,
        IReadOnlyCollection<int>? moduloIds = null, Guid? sesionId = null, DateTime? venceUtc = null)
    {
        UltimaSesion = sesionId;
        UltimoVencimiento = venceUtc;
        return ("access", venceUtc ?? DateTime.UtcNow.AddHours(12));
    }

    public System.Security.Claims.ClaimsPrincipal? ValidateToken(string token) => null;
}

/// <summary>Quiénes son SuperAdmin, qué usuarios tiene cada rol y cada galería, calculado de los otros dobles.</summary>
internal sealed class ControlEnMemoria(UsuariosEnMemoria usuarios, RolesEnMemoria roles, EmpresasEnMemoria empresas) : IControlAccesosRepository
{
    private bool EsSuperAdmin(Usuario u)
        => u.IsSuperAdmin || (roles.RolesDe.GetValueOrDefault(u.UsuarioId) ?? []).Any(id => ReglasSuperAdmin.EsElRolSuperAdmin(roles.Roles[id].Name));

    public Task<int> ContarSuperAdminsAsync(bool soloActivas)
        => Task.FromResult(usuarios.Users.Values.Count(u => EsSuperAdmin(u)
            && (soloActivas ? u.Estado == "Activo" : u.Estado != "Eliminado")));

    public Task<HashSet<int>> ListarIdsSuperAdminAsync()
        => Task.FromResult(usuarios.Users.Values.Where(EsSuperAdmin).Select(u => u.UsuarioId).ToHashSet());

    public Task<List<int>> ListarUsuarioIdsPorRolAsync(int rolId)
        => Task.FromResult(roles.RolesDe.Where(par => par.Value.Contains(rolId)).Select(par => par.Key).ToList());

    public Task<HashSet<int>> ListarUsuarioIdsDeGaleriasAsync(IReadOnlyCollection<int> empresaIds)
        => Task.FromResult(empresas.UsuarioEmpresas.Where(par => par.Value.Any(empresaIds.Contains)).Select(par => par.Key).ToHashSet());
}
