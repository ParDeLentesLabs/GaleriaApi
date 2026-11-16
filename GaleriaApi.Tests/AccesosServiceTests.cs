using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Services.Auth;
using GaleriaApi.Application.Interfaces.Security;
using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GaleriaApi.Tests;

public sealed class AccesosServiceTests
{
    private static readonly ActorAccesos Super = new(77, EsSuperAdmin: true);

    [Fact]
    public async Task ActualizarEstadoUsuarioAsync_WithInvalidState_ReturnsError()
    {
        var service = BuildService();

        var response = await service.ActualizarEstadoUsuarioAsync(10, "SUSPENDIDO", Super);

        Assert.False(response.Success);
        Assert.Equal("Estado invalido", response.Message);
    }

    [Fact]
    public async Task ActualizarEstadoUsuarioAsync_ForProtectedUserAndInactive_ReturnsError()
    {
        var usuarios = new FakeUsuarioRepository();
        usuarios.Users[1] = new Usuario { UsuarioId = 1, Estado = "Activo", IsProtectedSystemUser = true };
        var service = BuildService(usuarios: usuarios);

        var response = await service.ActualizarEstadoUsuarioAsync(1, "Inactivo", Super);

        Assert.False(response.Success);
        Assert.Equal("No se puede desactivar/eliminar el usuario protegido", response.Message);
    }

    [Fact]
    public async Task ReemplazarGaleriasDeUsuarioAsync_ForSuperAdmin_ReturnsError()
    {
        var usuarios = new FakeUsuarioRepository();
        usuarios.Users[2] = new Usuario { UsuarioId = 2, Estado = "Activo", IsSuperAdmin = true };
        var service = BuildService(usuarios: usuarios);

        var response = await service.ReemplazarGaleriasDeUsuarioAsync(2, [1, 2, 3], Super);

        Assert.False(response.Success);
        Assert.Equal("No se deben administrar galerias manualmente para SuperAdmin", response.Message);
    }

    [Fact]
    public async Task AsignarRolAUsuarioAsync_WhenRoleDoesNotExist_ReturnsError()
    {
        var usuarios = new FakeUsuarioRepository();
        usuarios.Users[3] = new Usuario { UsuarioId = 3, Estado = "Activo" };
        var roles = new FakeRolRepository();
        var service = BuildService(usuarios: usuarios, roles: roles);

        var response = await service.AsignarRolAUsuarioAsync(3, 999, Super);

        Assert.False(response.Success);
        Assert.Equal("Rol no encontrado", response.Message);
    }

    [Fact]
    public async Task AsignarRolAUsuarioAsync_WhenValid_AssignsRoleAndWritesAudit()
    {
        var usuarios = new FakeUsuarioRepository();
        usuarios.Users[4] = new Usuario { UsuarioId = 4, Estado = "Activo" };

        var roles = new FakeRolRepository();
        roles.Roles[1] = new Rol { RoleId = 1, Name = "AdminGaleria" };

        var auditoria = new FakeAuditoriaRepository();
        var service = BuildService(usuarios: usuarios, roles: roles, auditoria: auditoria);

        var response = await service.AsignarRolAUsuarioAsync(4, 1, new ActorAccesos(44, EsSuperAdmin: true));

        Assert.True(response.Success);
        Assert.Contains((4, 1), roles.AssignedRoles);
        Assert.Single(auditoria.Items);
        Assert.Equal("ACCESOS.USUARIO.ROL.ASIGNAR", auditoria.Items[0].accion);
    }

    [Fact]
    public async Task ListarAuditoriaAsync_ReturnsMappedItems()
    {
        var auditoria = new FakeAuditoriaRepository();
        auditoria.Items.Add((10, 22, "ACCION.TEST", "Usuario", "16", "detalle", DateTime.UtcNow));
        var service = BuildService(auditoria: auditoria);

        var response = await service.ListarAuditoriaAsync(take: 20);

        Assert.True(response.Success);
        Assert.NotNull(response.Data);
        Assert.Single(response.Data!);
        Assert.Equal("ACCION.TEST", response.Data[0].Accion);
        Assert.Equal(22, response.Data[0].ActorUsuarioId);
    }

    [Fact]
    public async Task ListarUsuariosAsync_WhenRoleContainsSuperAdmin_InferSuperAdminFlag()
    {
        var usuarios = new FakeUsuarioRepository();
        usuarios.Users[16] = new Usuario
        {
            UsuarioId = 16,
            Nombre = "Juan",
            Email = "juan@ejemplo.com",
            Estado = "Activo",
            IsSuperAdmin = false
        };

        var roles = new FakeRolRepository();
        roles.RolesByUsuario[16] =
        [
            new Rol { RoleId = 1, Name = "Admin" },
            new Rol { RoleId = 2, Name = "SuperAdmin" }
        ];

        var service = BuildService(usuarios: usuarios, roles: roles);

        var response = await service.ListarUsuariosAsync(Super);

        Assert.True(response.Success);
        Assert.NotNull(response.Data);
        var juan = Assert.Single(response.Data!);
        Assert.Equal("juan@ejemplo.com", juan.Email);
        Assert.True(juan.IsSuperAdmin);
        Assert.Contains("SuperAdmin", juan.Roles);
    }

    [Fact]
    public async Task ObtenerMatrizModulosAsync_ArmaCadaRolConUnaSolaConsulta()
    {
        var roles = new FakeRolRepository();
        roles.Roles[13] = new Rol { RoleId = 13, Name = "SuperAdmin" };
        roles.Roles[1009] = new Rol { RoleId = 1009, Name = "Cobranzas" };
        roles.Roles[5] = new Rol { RoleId = 5, Name = "Inactivo sin módulos" };
        var modulos = new FakeModuloRepository();
        modulos.Catalogo.AddRange([new Modulo { ModuloId = 30 }, new Modulo { ModuloId = 31 }, new Modulo { ModuloId = 34 }]);
        modulos.PorRol[1009] = [30, 31, 30];

        var response = await BuildService(roles: roles, modulos: modulos).ObtenerMatrizModulosAsync();

        Assert.True(response.Success);
        var porNombre = response.Data!.ToDictionary(r => r.Nombre);
        Assert.Equal([30, 31, 34], porNombre["SuperAdmin"].ModuloIds.Order());
        Assert.Equal([30, 31], porNombre["Cobranzas"].ModuloIds.Order());
        Assert.Empty(porNombre["Inactivo sin módulos"].ModuloIds);
        Assert.Equal(1, modulos.ConsultasDeTodos);
        Assert.Equal(0, modulos.ConsultasPorRol);
    }

    private static AccesosService BuildService(
        FakeRolRepository? roles = null,
        FakeUsuarioRepository? usuarios = null,
        FakeEmpresaRepository? empresas = null,
        FakeAuditoriaRepository? auditoria = null,
        FakeModuloRepository? modulos = null)
    {
        var reloj = new RelojDePrueba();
        var configuracion = new ConfigurationBuilder().Build();
        return new AccesosService(
            roles ?? new FakeRolRepository(),
            usuarios ?? new FakeUsuarioRepository(),
            empresas ?? new FakeEmpresaRepository(),
            modulos ?? new FakeModuloRepository(),
            auditoria ?? new FakeAuditoriaRepository(),
            new FakePasswordHasher(),
            new ControlEnMemoria(new UsuariosEnMemoria(), new RolesEnMemoria(), new EmpresasEnMemoria()),
            new BloqueosEnMemoria(),
            new AvisosEnMemoria(),
            new SesionService(new SesionesEnMemoria(), new SesionCache(reloj), reloj, configuracion),
            configuracion,
            NullLogger<AccesosService>.Instance);
    }

    private sealed class FakePasswordHasher : IPasswordHasher
    {
        public (byte[] hash, byte[] salt, string algorithm, int iterations) HashPassword(string password)
        {
            return ([1, 2, 3], [4, 5, 6], "PBKDF2", 10000);
        }

        public bool VerifyPassword(string password, byte[] storedHash, byte[] storedSalt, int iterations)
        {
            return true;
        }
    }

    private sealed class FakeRolRepository : IRolRepository
    {
        public Dictionary<int, Rol> Roles { get; } = [];
        public Dictionary<int, List<Rol>> RolesByUsuario { get; } = [];
        public List<(int usuarioId, int rolId)> AssignedRoles { get; } = [];

        public Task<List<Rol>> ListarAsync() => Task.FromResult(Roles.Values.ToList());

        public Task<Rol?> ObtenerPorIdAsync(int rolId)
            => Task.FromResult(Roles.TryGetValue(rolId, out var rol) ? rol : null);

        public Task<List<Rol>> ListarPorUsuarioAsync(int usuarioId)
            => Task.FromResult(RolesByUsuario.TryGetValue(usuarioId, out var roles) ? roles : new List<Rol>());

        public Task AsignarRolAUsuarioAsync(int usuarioId, int rolId)
        {
            AssignedRoles.Add((usuarioId, rolId));
            return Task.CompletedTask;
        }

        public Task<Dictionary<int, List<string>>> ListarRolesDeTodosAsync()
            => Task.FromResult(RolesByUsuario.ToDictionary(
                par => par.Key,
                par => par.Value.Select(r => r.Name).ToList()));

        public Task<bool> EsSoloLecturaAsync(int usuarioId) => Task.FromResult(false);

        public Task<bool> RevocarRolDeUsuarioAsync(int usuarioId, int rolId)
        {
            if (RolesByUsuario.TryGetValue(usuarioId, out var roles))
            {
                roles.RemoveAll(r => r.RoleId == rolId);
            }

            return Task.FromResult(true);
        }
    }

    private sealed class FakeUsuarioRepository : IUsuarioRepository
    {
        public Dictionary<int, Usuario> Users { get; } = [];

        public Task<Usuario?> ObtenerPorIdAsync(int usuarioId)
            => Task.FromResult(Users.TryGetValue(usuarioId, out var usuario) ? usuario : null);

        public Task<bool> ActualizarEstadoAsync(int usuarioId, string estado)
        {
            if (!Users.TryGetValue(usuarioId, out var usuario))
            {
                return Task.FromResult(false);
            }

            usuario.Estado = estado;
            return Task.FromResult(true);
        }

        public Task<bool> ActualizarPasswordAsync(int usuarioId, byte[] passwordHash, byte[] passwordSalt, string hashAlgorithm, int iteraciones)
            => Task.FromResult(true);

        public Task<(byte[] Hash, byte[] Salt, int Iteraciones)?> ObtenerCredencialesAsync(int usuarioId)
            => Task.FromResult<(byte[], byte[], int)?>(null);

        public Task<bool> ExisteOtroConEmailAsync(int usuarioId, string emailNormalizado)
            => Task.FromResult(false);

        public Task<List<Usuario>> ListarAsync() => Task.FromResult(Users.Values.ToList());

        public Task<int> InsertarUsuarioAsync(string nombre, string? apellido, string email, string emailNormalizado, string? nombreUsuario, byte[] passwordHash, byte[] passwordSalt, string hashAlgorithm, int iteraciones)
            => throw new NotImplementedException();

        public Task<Usuario?> ObtenerPorEmailONombreUsuarioAsync(string? emailNormalizado, string? nombreUsuario)
            => throw new NotImplementedException();

        public Task<bool> ExistePorEmailAsync(string email)
            => throw new NotImplementedException();

        public Task<int> ActualizarAsync(int usuarioId, string nombre, string? apellido, string email, string? nombreUsuario, string? telefono, string? estado)
            => throw new NotImplementedException();
    }

    private sealed class FakeEmpresaRepository : IEmpresaRepository
    {
        public Dictionary<int, Empresa> Empresas { get; } = [];
        public Dictionary<int, List<int>> UsuarioEmpresas { get; } = [];

        public Task<List<Empresa>> ListarActivasAsync()
            => Task.FromResult(Empresas.Values.Where(e => e.Activo).ToList());

        public Task<List<Empresa>> ListarPorUsuarioAsync(int usuarioId)
        {
            if (!UsuarioEmpresas.TryGetValue(usuarioId, out var empresaIds))
            {
                return Task.FromResult(new List<Empresa>());
            }

            var result = Empresas.Values.Where(e => empresaIds.Contains(e.EmpresaId)).ToList();
            return Task.FromResult(result);
        }

        public Task<Empresa?> ObtenerPorIdAsync(int empresaId)
            => Task.FromResult(Empresas.TryGetValue(empresaId, out var empresa) ? empresa : null);

        public Task<bool> UsuarioTieneAccesoAsync(int usuarioId, int empresaId)
            => Task.FromResult(UsuarioEmpresas.TryGetValue(usuarioId, out var ids) && ids.Contains(empresaId));

        public Task<bool> AsignarUsuarioAEmpresaAsync(int usuarioId, int empresaId)
        {
            if (!UsuarioEmpresas.TryGetValue(usuarioId, out var ids))
            {
                ids = [];
                UsuarioEmpresas[usuarioId] = ids;
            }

            if (!ids.Contains(empresaId))
            {
                ids.Add(empresaId);
            }

            return Task.FromResult(true);
        }

        public Task<bool> RevocarUsuarioDeEmpresaAsync(int usuarioId, int empresaId)
        {
            var removed = UsuarioEmpresas.TryGetValue(usuarioId, out var ids) && ids.Remove(empresaId);
            return Task.FromResult(removed);
        }

        public Task ReemplazarEmpresasDeUsuarioAsync(int usuarioId, IReadOnlyCollection<int> empresaIds)
        {
            UsuarioEmpresas[usuarioId] = empresaIds.Distinct().ToList();
            return Task.CompletedTask;
        }
    }

    private sealed class FakeModuloRepository : IModuloRepository
    {
        public List<Modulo> Catalogo { get; } = [];
        public Dictionary<int, List<int>> PorRol { get; } = [];
        public int ConsultasPorRol { get; private set; }
        public int ConsultasDeTodos { get; private set; }

        public Task<List<Modulo>> ListarCatalogoAsync()
            => Task.FromResult(Catalogo.ToList());

        public Task<List<Modulo>> ListarPorRoleAsync(int roleId)
            => Task.FromResult(new List<Modulo>());

        public Task<List<Modulo>> ListarPorUsuarioAsync(int usuarioId)
            => Task.FromResult(new List<Modulo>());

        public Task<List<int>> ListarModuloIdsPorRolAsync(int roleId)
        {
            ConsultasPorRol++;
            return Task.FromResult(PorRol.TryGetValue(roleId, out var ids) ? ids.ToList() : []);
        }

        public Task<Dictionary<int, List<int>>> ListarModuloIdsDeTodosLosRolesAsync()
        {
            ConsultasDeTodos++;
            return Task.FromResult(PorRol.ToDictionary(x => x.Key, x => x.Value.ToList()));
        }

        public Task ReemplazarModulosPorRolAsync(int roleId, IReadOnlyCollection<int> moduloIds)
            => Task.CompletedTask;
    }

    private sealed class FakeAuditoriaRepository : IAuditoriaSeguridadRepository
    {
        public List<(long id, int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle, DateTime fechaUtc)> Items { get; } = [];

        public Task RegistrarAsync(int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle)
        {
            Items.Add((Items.Count + 1, actorUsuarioId, accion, entidad, entidadId, detalle, DateTime.UtcNow));
            return Task.CompletedTask;
        }

        public Task<List<(long id, int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle, DateTime fechaUtc)>>
            ListarAsync(int? actorUsuarioId = null, string? accion = null, DateTime? desdeUtc = null, DateTime? hastaUtc = null, int take = 100)
        {
            IEnumerable<(long id, int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle, DateTime fechaUtc)> query = Items;

            if (actorUsuarioId.HasValue)
            {
                query = query.Where(x => x.actorUsuarioId == actorUsuarioId.Value);
            }

            if (!string.IsNullOrWhiteSpace(accion))
            {
                query = query.Where(x => x.accion == accion);
            }

            if (desdeUtc.HasValue)
            {
                query = query.Where(x => x.fechaUtc >= desdeUtc.Value);
            }

            if (hastaUtc.HasValue)
            {
                query = query.Where(x => x.fechaUtc <= hastaUtc.Value);
            }

            return Task.FromResult(query.Take(take).ToList());
        }
    }
}
