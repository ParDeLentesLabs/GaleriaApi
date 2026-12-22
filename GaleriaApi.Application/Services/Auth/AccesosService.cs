using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Interfaces.Auth;
using GaleriaApi.Application.Interfaces.Security;
using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Domain.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace GaleriaApi.Application.Services.Auth;

public sealed class AccesosService : IAccesosService
{
    private static readonly HashSet<string> EstadosValidos = ["Activo", "Inactivo", "Eliminado"];

    // Dar el rol SuperAdmin cuenta y compara: una sola persona a la vez para que dos pedidos no pasen el tope juntos.
    private static readonly SemaphoreSlim CandadoSuperAdmin = new(1, 1);

    private readonly IRolRepository _rolRepository;
    private readonly IUsuarioRepository _usuarioRepository;
    private readonly IEmpresaRepository _empresaRepository;
    private readonly IModuloRepository _moduloRepository;
    private readonly IAuditoriaSeguridadRepository _auditoriaSeguridadRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IControlAccesosRepository _control;
    private readonly IBloqueoIngresoRepository _bloqueos;
    private readonly IAvisoSeguridadRepository _avisos;
    private readonly ISesionService _sesiones;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AccesosService> _logger;

    /// <summary>
    /// Lo que ve el usuario cuando algo falla sin un motivo previsto: el detalle (con nombres de la base, de las tablas o de
    /// las clases) queda en el log y no en la respuesta (F-06 del CODIGO 123).
    /// </summary>
    private const string ErrorInesperado =
        "No se pudo completar por un error del servidor (quedó registrado). Inténtelo de nuevo; si sigue, avise a la administración.";

    public AccesosService(
        IRolRepository rolRepository,
        IUsuarioRepository usuarioRepository,
        IEmpresaRepository empresaRepository,
        IModuloRepository moduloRepository,
        IAuditoriaSeguridadRepository auditoriaSeguridadRepository,
        IPasswordHasher passwordHasher,
        IControlAccesosRepository control,
        IBloqueoIngresoRepository bloqueos,
        IAvisoSeguridadRepository avisos,
        ISesionService sesiones,
        IConfiguration configuration,
        ILogger<AccesosService> logger)
    {
        _rolRepository = rolRepository;
        _usuarioRepository = usuarioRepository;
        _empresaRepository = empresaRepository;
        _moduloRepository = moduloRepository;
        _auditoriaSeguridadRepository = auditoriaSeguridadRepository;
        _passwordHasher = passwordHasher;
        _control = control;
        _bloqueos = bloqueos;
        _avisos = avisos;
        _sesiones = sesiones;
        _configuration = configuration;
        _logger = logger;
    }

    // ── Roles y módulos (solo SuperAdmin) ──────────────────────────────────────────────────────────

    public async Task<ApiResponse<List<RolAccesoDto>>> ListarRolesAsync()
    {
        try
        {
            var roles = await _rolRepository.ListarAsync();
            return ApiResponse<List<RolAccesoDto>>.SuccessResponse(roles.Select(MapRol).ToList());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listando roles de accesos");
            return ApiResponse<List<RolAccesoDto>>.ErrorResponse("Error listando roles", [ErrorInesperado]);
        }
    }

    /// <summary>
    /// Los roles que se pueden dar al crear o editar un usuario: los activos. Un administrador de galería no ve el de
    /// SuperAdmin, porque no puede darlo.
    /// </summary>
    public async Task<ApiResponse<List<RolAccesoDto>>> ListarRolesAsignablesAsync(ActorAccesos actor)
    {
        try
        {
            var roles = (await _rolRepository.ListarAsync())
                .Where(r => r.Activo && (actor.EsSuperAdmin || !ReglasSuperAdmin.EsElRolSuperAdmin(r.Name)))
                .Select(MapRol)
                .ToList();
            return ApiResponse<List<RolAccesoDto>>.SuccessResponse(roles);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listando roles asignables");
            return ApiResponse<List<RolAccesoDto>>.ErrorResponse("Error listando roles", [ErrorInesperado]);
        }
    }

    private static RolAccesoDto MapRol(Rol x) => new()
    {
        RoleId = x.RoleId,
        Name = x.Name,
        Description = x.Description,
        IsSystemRole = x.IsSystemRole,
        Activo = x.Activo,
        SoloLectura = x.SoloLectura,
    };

    public async Task<ApiResponse<List<ModuloAccesoDto>>> ListarModulosCatalogoAsync()
    {
        try
        {
            var modulos = await _moduloRepository.ListarCatalogoAsync();
            var data = modulos.Select(x => new ModuloAccesoDto
            {
                ModuloId = x.ModuloId,
                Nombre = x.Nombre,
                ParentModuloId = x.ParentModuloId,
                Url = x.Url,
                Icono = x.Icono,
                Orden = x.Orden ?? 0,
                IsClickable = x.IsClickable,
                Habilitado = x.Habilitado
            }).ToList();

            return ApiResponse<List<ModuloAccesoDto>>.SuccessResponse(data);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listando catalogo de modulos para accesos");
            return ApiResponse<List<ModuloAccesoDto>>.ErrorResponse("Error listando modulos", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<List<int>>> ListarModulosPorRolAsync(int rolId)
    {
        try
        {
            var rol = await _rolRepository.ObtenerPorIdAsync(rolId);
            if (rol is null)
            {
                return ApiResponse<List<int>>.ErrorResponse("Rol no encontrado");
            }

            if (ReglasSuperAdmin.EsElRolSuperAdmin(rol.Name))
            {
                var catalogo = await _moduloRepository.ListarCatalogoAsync();
                var todosLosModulos = catalogo.Select(x => x.ModuloId).Distinct().ToList();
                return ApiResponse<List<int>>.SuccessResponse(todosLosModulos);
            }

            var moduloIds = await _moduloRepository.ListarModuloIdsPorRolAsync(rolId);
            return ApiResponse<List<int>>.SuccessResponse(moduloIds.Distinct().ToList());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listando modulos por rol {RolId}", rolId);
            return ApiResponse<List<int>>.ErrorResponse("Error listando modulos del rol", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<string>> ReemplazarModulosPorRolAsync(int rolId, IReadOnlyCollection<int> moduloIds, ActorAccesos actor)
    {
        try
        {
            if (!actor.EsSuperAdmin)
            {
                return ApiResponse<string>.SinAlcance("La matriz de módulos de los roles solo la cambia un SuperAdmin.");
            }

            var rol = await _rolRepository.ObtenerPorIdAsync(rolId);
            if (rol is null)
            {
                return ApiResponse<string>.ErrorResponse("Rol no encontrado");
            }

            if (ReglasSuperAdmin.EsElRolSuperAdmin(rol.Name))
            {
                return ApiResponse<string>.ErrorResponse("SuperAdmin tiene acceso global a todos los modulos y no puede limitarse");
            }

            var ids = moduloIds
                .Where(x => x > 0)
                .Distinct()
                .ToList();

            var catalogo = await _moduloRepository.ListarCatalogoAsync();
            var catalogoIds = catalogo.Select(x => x.ModuloId).ToHashSet();

            foreach (var moduloId in ids)
            {
                if (!catalogoIds.Contains(moduloId))
                {
                    return ApiResponse<string>.ErrorResponse($"Modulo invalido: {moduloId}");
                }
            }

            await _moduloRepository.ReemplazarModulosPorRolAsync(rolId, ids);

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actor.UsuarioId,
                "ACCESOS.ROL.MODULOS.REEMPLAZAR",
                "Rol",
                rolId.ToString(),
                $"ModuloIds=[{string.Join(',', ids)}]");

            // Los módulos viajan en el token: quienes tienen este rol vuelven a ingresar para recibir los nuevos (S-11).
            var afectados = await _control.ListarUsuarioIdsPorRolAsync(rolId);
            await _sesiones.CerrarDeUsuariosAsync(afectados, MotivosCierreSesion.Permisos, actor.SesionId);

            return ApiResponse<string>.SuccessResponse("OK", "Visibilidad de modulos actualizada para el rol");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reemplazando modulos para rol {RolId}", rolId);
            return ApiResponse<string>.ErrorResponse("Error actualizando visibilidad de modulos", [ErrorInesperado]);
        }
    }

    // ── Usuarios ───────────────────────────────────────────────────────────────────────────────────

    public async Task<ApiResponse<List<UsuarioDto>>> ListarUsuariosAsync(ActorAccesos actor)
    {
        try
        {
            var usuarios = await _usuarioRepository.ListarAsync();

            // Una sola consulta con todos los pares usuario-rol: antes se preguntaba
            // usuario por usuario y la pantalla tardaba segundos en abrir.
            // S-30: el rol es por galería. Se muestra el que la persona tiene en la galería en la que se está trabajando; a
            // quien no trabaja en ella (lo ve el SuperAdmin), el de sus galerías.
            var rolesPorUsuario = await _rolRepository.ListarRolesDeTodosAsync();
            if (actor.EmpresaId is int galeriaActual)
            {
                var enEsta = await _rolRepository.ListarRolesDeTodosEnGaleriaAsync(galeriaActual);
                var deEsta = await _control.ListarUsuarioIdsDeGaleriasAsync([galeriaActual]);
                foreach (var id in deEsta)
                {
                    rolesPorUsuario[id] = enEsta.TryGetValue(id, out var propios) ? propios : [];
                }
            }
            var seguridad = await _bloqueos.ListarAsync();
            var ahora = DateTimeOffset.UtcNow;

            IEnumerable<Usuario> visibles = usuarios;
            HashSet<int> conOtraGaleria = [];
            if (!actor.EsSuperAdmin)
            {
                // Un administrador de galería ve a los usuarios de sus galerías, y a ningún SuperAdmin.
                var galerias = await GaleriasDelActorAsync(actor);
                var deSusGalerias = await _control.ListarUsuarioIdsDeGaleriasAsync(galerias);
                var superAdmins = await _control.ListarIdsSuperAdminAsync();
                visibles = usuarios.Where(u => deSusGalerias.Contains(u.UsuarioId) && !superAdmins.Contains(u.UsuarioId));

                // Quien además trabaja en una galería ajena lo administra el SuperAdmin (S-29/S-30).
                var ajenas = (await _empresaRepository.ListarActivasAsync())
                    .Select(e => e.EmpresaId).Where(id => !galerias.Contains(id)).ToList();
                if (ajenas.Count > 0) conOtraGaleria = await _control.ListarUsuarioIdsDeGaleriasAsync(ajenas);
            }

            var resultado = visibles.Select(usuario =>
            {
                var roles = rolesPorUsuario.TryGetValue(usuario.UsuarioId, out var r) ? r : [];
                var isSuperAdminByRole = roles.Any(ReglasSuperAdmin.EsElRolSuperAdmin);
                seguridad.TryGetValue(usuario.UsuarioId, out var info);
                var bloqueo = info?.Bloqueo ?? EstadoBloqueo.Limpio;
                return new UsuarioDto
                {
                    UsuarioId = usuario.UsuarioId,
                    Nombre = usuario.Nombre,
                    Apellido = usuario.Apellido,
                    Email = usuario.Email,
                    NombreUsuario = usuario.NombreUsuario,
                    ImagenPerfil = usuario.ImagenPerfil,
                    Telefono = usuario.Telefono,
                    Estado = usuario.Estado,
                    IsSuperAdmin = usuario.IsSuperAdmin || isSuperAdminByRole,
                    IsProtectedSystemUser = usuario.IsProtectedSystemUser,
                    FechaCreacion = usuario.FechaCreacion,
                    Roles = roles.ToList(),
                    Bloqueada = bloqueo.CuentaBloqueada,
                    BloqueadaHasta = ReglasBloqueoIngreso.EstaBloqueadaPorTiempo(bloqueo, ahora) ? bloqueo.BloqueadoHasta : null,
                    UltimoIngresoUtc = info?.UltimoIngresoUtc,
                    LaAdministraSuperAdmin = conOtraGaleria.Contains(usuario.UsuarioId),
                };
            }).ToList();

            return ApiResponse<List<UsuarioDto>>.SuccessResponse(resultado);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listando usuarios de accesos");
            return ApiResponse<List<UsuarioDto>>.ErrorResponse("Error listando usuarios", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<List<EmpresaDto>>> ListarEmpresasActivasAsync(ActorAccesos actor)
    {
        try
        {
            var empresas = await _empresaRepository.ListarActivasAsync();
            if (!actor.EsSuperAdmin)
            {
                // Un administrador de galería solo puede dar las galerías que él tiene.
                var propias = (await GaleriasDelActorAsync(actor)).ToHashSet();
                empresas = empresas.Where(e => propias.Contains(e.EmpresaId)).ToList();
            }

            return ApiResponse<List<EmpresaDto>>.SuccessResponse(empresas.Select(MapEmpresa).ToList());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listando empresas activas");
            return ApiResponse<List<EmpresaDto>>.ErrorResponse("Error listando empresas", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<UsuarioDto>> CrearUsuarioAsync(CrearUsuarioAccesoRequestDto request, ActorAccesos actor)
    {
        var tomoElCandado = false;
        try
        {
            var email = request.Email.Trim();
            var emailExiste = await _usuarioRepository.ExistePorEmailAsync(email);
            if (emailExiste)
            {
                return ApiResponse<UsuarioDto>.ErrorResponse("El email ya esta registrado", ["Email ya existe en el sistema"]);
            }

            var rol = await _rolRepository.ObtenerPorIdAsync(request.RolId);
            if (rol is null)
            {
                return ApiResponse<UsuarioDto>.ErrorResponse("Rol no encontrado");
            }

            // Como al asignar un rol: uno archivado no se le pone a nadie más, tampoco al crear el usuario (F-04).
            if (!rol.Activo)
            {
                return ApiResponse<UsuarioDto>.ErrorResponse($"El rol \"{rol.Name}\" está archivado y ya no puede asignarse.");
            }

            var empresaIds = request.EmpresaIds
                .Where(x => x > 0)
                .Distinct()
                .ToList();

            var isSuperAdminRole = ReglasSuperAdmin.EsElRolSuperAdmin(rol.Name);

            // F-03: el rol SuperAdmin solo lo da un SuperAdmin, y hay un máximo de cuentas.
            if (isSuperAdminRole)
            {
                if (!actor.EsSuperAdmin)
                {
                    return ApiResponse<UsuarioDto>.SinAlcance("Solo un SuperAdmin puede crear a otro SuperAdmin.");
                }

                await CandadoSuperAdmin.WaitAsync();
                tomoElCandado = true;
                var motivo = await MotivoParaNoDarSuperAdminAsync(email, yaTieneElRol: false);
                if (motivo is not null) return ApiResponse<UsuarioDto>.ErrorResponse(motivo);
            }

            if (!actor.EsSuperAdmin)
            {
                var propias = (await GaleriasDelActorAsync(actor)).ToHashSet();
                if (empresaIds.Any(id => !propias.Contains(id)))
                {
                    return ApiResponse<UsuarioDto>.SinAlcance("Solo puede asignar galerías suyas.");
                }
            }

            if (!isSuperAdminRole)
            {
                if (empresaIds.Count == 0)
                {
                    return ApiResponse<UsuarioDto>.ErrorResponse("Debe asignar al menos una galeria para el usuario");
                }

                foreach (var empresaId in empresaIds)
                {
                    var empresa = await _empresaRepository.ObtenerPorIdAsync(empresaId);
                    if (empresa is null || !empresa.Activo)
                    {
                        return ApiResponse<UsuarioDto>.ErrorResponse($"Empresa invalida o inactiva: {empresaId}");
                    }
                }
            }

            var (hash, salt, algorithm, iterations) = _passwordHasher.HashPassword(request.Password);
            var emailNormalizado = email.ToUpperInvariant();

            var usuarioId = await _usuarioRepository.InsertarUsuarioAsync(
                nombre: request.Nombre.Trim(),
                apellido: string.IsNullOrWhiteSpace(request.Apellido) ? null : request.Apellido.Trim(),
                email: email,
                emailNormalizado: emailNormalizado,
                nombreUsuario: string.IsNullOrWhiteSpace(request.NombreUsuario) ? null : request.NombreUsuario.Trim(),
                passwordHash: hash,
                passwordSalt: salt,
                hashAlgorithm: algorithm,
                iteraciones: iterations);

            if (!string.IsNullOrWhiteSpace(request.Telefono))
            {
                await _usuarioRepository.ActualizarAsync(
                    usuarioId,
                    request.Nombre.Trim(),
                    string.IsNullOrWhiteSpace(request.Apellido) ? null : request.Apellido.Trim(),
                    email,
                    string.IsNullOrWhiteSpace(request.NombreUsuario) ? null : request.NombreUsuario.Trim(),
                    request.Telefono.Trim(),
                    "Activo");
            }

            if (isSuperAdminRole)
            {
                await _rolRepository.AsignarRolEnGaleriaAsync(usuarioId, request.RolId, null);
            }
            else
            {
                await _empresaRepository.ReemplazarEmpresasDeUsuarioAsync(usuarioId, empresaIds);

                // S-30: el rol se da en cada una de las galerías elegidas; después se le puede cambiar en una sola.
                foreach (var empresaId in empresaIds)
                {
                    await _rolRepository.AsignarRolEnGaleriaAsync(usuarioId, request.RolId, empresaId);
                }
            }

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actor.UsuarioId,
                "ACCESOS.USUARIO.CREAR",
                "Usuario",
                usuarioId.ToString(),
                $"RolId={request.RolId}; EmpresaIds=[{string.Join(',', empresaIds)}]");

            var usuarioCreado = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            var roles = await _rolRepository.ListarPorUsuarioAsync(usuarioId);

            var response = new UsuarioDto
            {
                UsuarioId = usuarioId,
                Nombre = usuarioCreado?.Nombre ?? request.Nombre.Trim(),
                Apellido = usuarioCreado?.Apellido,
                Email = usuarioCreado?.Email ?? email,
                NombreUsuario = usuarioCreado?.NombreUsuario,
                ImagenPerfil = usuarioCreado?.ImagenPerfil,
                Telefono = usuarioCreado?.Telefono,
                Estado = usuarioCreado?.Estado ?? "Activo",
                IsSuperAdmin = usuarioCreado?.IsSuperAdmin ?? isSuperAdminRole,
                IsProtectedSystemUser = usuarioCreado?.IsProtectedSystemUser ?? false,
                FechaCreacion = usuarioCreado?.FechaCreacion ?? DateTime.UtcNow,
                Roles = roles.Select(r => r.Name).ToList()
            };

            return ApiResponse<UsuarioDto>.SuccessResponse(response, "Usuario creado correctamente");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creando usuario desde modulo de accesos");
            return ApiResponse<UsuarioDto>.ErrorResponse("Error creando usuario", [ErrorInesperado]);
        }
        finally
        {
            if (tomoElCandado) CandadoSuperAdmin.Release();
        }
    }

    public async Task<ApiResponse<string>> AsignarRolAUsuarioAsync(int usuarioId, int rolId, ActorAccesos actor)
    {
        var tomoElCandado = false;
        try
        {
            // Un rol archivado no se le pone a nadie mas: son los heredados que quedaron
            // de versiones anteriores y su reparto de modulos ya no responde a nada.
            var rolPedido = await _rolRepository.ObtenerPorIdAsync(rolId);
            if (rolPedido is not null && !rolPedido.Activo)
            {
                return ApiResponse<string>.ErrorResponse(
                    $"El rol \"{rolPedido.Name}\" está archivado y ya no puede asignarse.");
            }

            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<string>.ErrorResponse("Usuario no encontrado");
            }

            var rol = await _rolRepository.ObtenerPorIdAsync(rolId);
            if (rol is null)
            {
                return ApiResponse<string>.ErrorResponse("Rol no encontrado");
            }

            // S-30: el rol es de la persona en una galería. Un administrador puede cambiárselo en la suya aunque esa persona
            // trabaje también en otras: allá conserva el que tiene.
            var alcance = await ValidarAlcanceAsync(actor, usuario, soloConsulta: true);
            if (alcance is not null) return ApiResponse<string>.SinAlcance(alcance);

            var esRolSuperAdmin = ReglasSuperAdmin.EsElRolSuperAdmin(rol.Name);
            int? galeria = null;
            if (!esRolSuperAdmin)
            {
                var (enGaleria, sinAlcance, error) = await GaleriaDelCambioDeRolAsync(actor, usuario);
                if (sinAlcance is not null) return ApiResponse<string>.SinAlcance(sinAlcance);
                if (error is not null) return ApiResponse<string>.ErrorResponse(error);
                galeria = enGaleria;
            }

            if (usuario.IsProtectedSystemUser && !esRolSuperAdmin)
            {
                return ApiResponse<string>.ErrorResponse("El usuario protegido solo puede mantener rol SuperAdmin");
            }

            // F-03: el rol SuperAdmin solo lo da un SuperAdmin, a quien figura en la lista autorizada y mientras haya lugar.
            if (esRolSuperAdmin)
            {
                if (!actor.EsSuperAdmin)
                {
                    return ApiResponse<string>.SinAlcance("Solo un SuperAdmin puede dar el rol SuperAdmin.");
                }

                await CandadoSuperAdmin.WaitAsync();
                tomoElCandado = true;
                var yaLoTiene = (await _rolRepository.ListarPorUsuarioAsync(usuarioId)).Any(r => r.RoleId == rolId);
                var motivo = await MotivoParaNoDarSuperAdminAsync(usuario.Email, yaLoTiene || usuario.IsSuperAdmin);
                if (motivo is not null) return ApiResponse<string>.ErrorResponse(motivo);
            }

            await _rolRepository.AsignarRolEnGaleriaAsync(usuarioId, rolId, galeria);

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actor.UsuarioId,
                "ACCESOS.USUARIO.ROL.ASIGNAR",
                "Usuario",
                usuarioId.ToString(),
                galeria is null ? $"RolId={rolId}; en todas sus galerías" : $"RolId={rolId}; EmpresaId={galeria}");

            // Los roles viajan en el token: vuelve a ingresar para recibir los nuevos permisos.
            await _sesiones.CerrarDeUsuariosAsync([usuarioId], MotivosCierreSesion.Permisos, actor.SesionId);

            return ApiResponse<string>.SuccessResponse("OK", "Rol asignado correctamente");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error asignando rol a usuario {UsuarioId}", usuarioId);
            return ApiResponse<string>.ErrorResponse("Error asignando rol", [ErrorInesperado]);
        }
        finally
        {
            if (tomoElCandado) CandadoSuperAdmin.Release();
        }
    }

    public async Task<ApiResponse<string>> RevocarRolDeUsuarioAsync(int usuarioId, int rolId, ActorAccesos actor)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<string>.ErrorResponse("Usuario no encontrado");
            }

            var rol = await _rolRepository.ObtenerPorIdAsync(rolId);
            if (rol is null)
            {
                return ApiResponse<string>.ErrorResponse("Rol no encontrado");
            }

            var alcance = await ValidarAlcanceAsync(actor, usuario, soloConsulta: true);
            if (alcance is not null) return ApiResponse<string>.SinAlcance(alcance);

            var esSuperAdmin = ReglasSuperAdmin.EsElRolSuperAdmin(rol.Name);

            // S-30: se quita en la galería en la que se trabaja; en las demás galerías de la persona lo conserva.
            int? galeria = null;
            if (!esSuperAdmin)
            {
                var (enGaleria, sinAlcance, error) = await GaleriaDelCambioDeRolAsync(actor, usuario);
                if (sinAlcance is not null) return ApiResponse<string>.SinAlcance(sinAlcance);
                if (error is not null) return ApiResponse<string>.ErrorResponse(error);
                galeria = enGaleria;
            }

            var rolesActuales = await _rolRepository.ListarPorUsuarioEnGaleriaAsync(usuarioId, galeria);
            var roleExists = rolesActuales.Any(r => r.RoleId == rolId);
            if (!roleExists)
            {
                return ApiResponse<string>.ErrorResponse("El usuario no tiene asignado ese rol");
            }
            if (usuario.IsProtectedSystemUser && esSuperAdmin)
            {
                return ApiResponse<string>.ErrorResponse("No se puede revocar rol SuperAdmin a un usuario protegido");
            }

            if (esSuperAdmin)
            {
                if (actor.UsuarioId == usuarioId)
                {
                    return ApiResponse<string>.ErrorResponse("No puede quitarse a sí mismo el rol SuperAdmin: lo hace otro SuperAdmin.");
                }

                var motivo = await MotivoParaNoQuedarSinSuperAdminAsync(usuario);
                if (motivo is not null) return ApiResponse<string>.ErrorResponse(motivo);
            }

            bool ok;
            if (galeria is int enGaleriaActual)
            {
                var otras = (await _empresaRepository.ListarPorUsuarioAsync(usuarioId))
                    .Select(e => e.EmpresaId).Where(id => id != enGaleriaActual).ToList();
                ok = await _rolRepository.RevocarRolEnGaleriaAsync(usuarioId, rolId, enGaleriaActual, otras);
            }
            else
            {
                ok = await _rolRepository.RevocarRolDeUsuarioAsync(usuarioId, rolId);
            }

            if (!ok)
            {
                return ApiResponse<string>.ErrorResponse("No se pudo revocar el rol");
            }

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actor.UsuarioId,
                "ACCESOS.USUARIO.ROL.REVOCAR",
                "Usuario",
                usuarioId.ToString(),
                galeria is null ? $"RolId={rolId}; en todas sus galerías" : $"RolId={rolId}; EmpresaId={galeria}");

            await _sesiones.CerrarDeUsuariosAsync([usuarioId], MotivosCierreSesion.Permisos, actor.SesionId);

            return ApiResponse<string>.SuccessResponse("OK", "Rol revocado correctamente");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error revocando rol {RolId} a usuario {UsuarioId}", rolId, usuarioId);
            return ApiResponse<string>.ErrorResponse("Error revocando rol", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<string>> ActualizarEstadoUsuarioAsync(int usuarioId, string estado, ActorAccesos actor)
    {
        var tomoElCandado = false;
        try
        {
            if (!EstadosValidos.Contains(estado))
            {
                return ApiResponse<string>.ErrorResponse("Estado invalido", ["Valores permitidos: Activo, Inactivo, Eliminado"]);
            }

            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<string>.ErrorResponse("Usuario no encontrado");
            }

            var alcance = await ValidarAlcanceAsync(actor, usuario);
            if (alcance is not null) return ApiResponse<string>.SinAlcance(alcance);

            if (usuario.IsProtectedSystemUser && !string.Equals(estado, "Activo", StringComparison.OrdinalIgnoreCase))
            {
                return ApiResponse<string>.ErrorResponse("No se puede desactivar/eliminar el usuario protegido");
            }

            var esSuperAdmin = await EsSuperAdminAsync(usuario);
            var seDaDeBaja = !string.Equals(estado, "Activo", StringComparison.OrdinalIgnoreCase);
            if (esSuperAdmin)
            {
                if (actor.UsuarioId == usuarioId && !string.Equals(estado, usuario.Estado, StringComparison.OrdinalIgnoreCase))
                {
                    return ApiResponse<string>.ErrorResponse("No puede cambiar su propio estado: lo hace otro SuperAdmin.");
                }

                if (seDaDeBaja)
                {
                    var motivo = await MotivoParaNoQuedarSinSuperAdminAsync(usuario);
                    if (motivo is not null) return ApiResponse<string>.ErrorResponse(motivo);
                }

                // Un SuperAdmin eliminado no cuenta para el tope: volver a activarlo lo vuelve a contar.
                if (string.Equals(usuario.Estado, "Eliminado", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(estado, "Eliminado", StringComparison.OrdinalIgnoreCase))
                {
                    await CandadoSuperAdmin.WaitAsync();
                    tomoElCandado = true;
                    var motivo = await MotivoParaNoDarSuperAdminAsync(usuario.Email, yaTieneElRol: false);
                    if (motivo is not null) return ApiResponse<string>.ErrorResponse(motivo);
                }
            }

            var actualizado = await _usuarioRepository.ActualizarEstadoAsync(usuarioId, estado);
            if (!actualizado)
            {
                return ApiResponse<string>.ErrorResponse("No se pudo actualizar el estado");
            }

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actor.UsuarioId,
                "ACCESOS.USUARIO.ESTADO.ACTUALIZAR",
                "Usuario",
                usuarioId.ToString(),
                $"Estado={estado}");

            if (seDaDeBaja)
            {
                await _sesiones.CerrarDeUsuariosAsync([usuarioId], MotivosCierreSesion.Estado, actor.SesionId);
            }

            return ApiResponse<string>.SuccessResponse("OK", "Estado actualizado correctamente");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error actualizando estado para usuario {UsuarioId}", usuarioId);
            return ApiResponse<string>.ErrorResponse("Error actualizando estado", [ErrorInesperado]);
        }
        finally
        {
            if (tomoElCandado) CandadoSuperAdmin.Release();
        }
    }

    /// <summary>
    /// Corrige los datos de un usuario. Hasta ahora un nombre mal escrito quedaba mal
    /// para siempre y un cambio de correo obligaba a crear otra cuenta, perdiendo el
    /// historial de esa persona.
    /// </summary>
    public async Task<ApiResponse<UsuarioDto>> ActualizarUsuarioAsync(
        int usuarioId, ActualizarUsuarioRequestDto request, ActorAccesos actor)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<UsuarioDto>.ErrorResponse("Usuario no encontrado");
            }

            var alcance = await ValidarAlcanceAsync(actor, usuario);
            if (alcance is not null) return ApiResponse<UsuarioDto>.SinAlcance(alcance);

            var email = request.Email.Trim();
            var emailNormalizado = email.ToUpperInvariant();

            if (await _usuarioRepository.ExisteOtroConEmailAsync(usuarioId, emailNormalizado))
            {
                return ApiResponse<UsuarioDto>.ErrorResponse("Ya existe otro usuario con ese correo");
            }

            // El correo es con lo que se inicia sesion: cambiarlo se audita aparte.
            var cambioCorreo = !string.Equals(usuario.Email, email, StringComparison.OrdinalIgnoreCase);

            // Cambiar el correo de un SuperAdmin por uno fuera de la lista autorizada lo dejaría fuera de las reglas de F-03.
            if (cambioCorreo && await EsSuperAdminAsync(usuario))
            {
                var permitidos = CorreosSuperAdminPermitidos();
                if (permitidos.Count > 0 && !permitidos.Contains(email, StringComparer.OrdinalIgnoreCase))
                {
                    return ApiResponse<UsuarioDto>.ErrorResponse(
                        "Ese correo no está en la lista de SuperAdmin autorizados del servidor.");
                }
            }

            await _usuarioRepository.ActualizarAsync(
                usuarioId,
                request.Nombre.Trim(),
                request.Apellido?.Trim(),
                email,
                usuario.NombreUsuario,
                request.Telefono?.Trim(),
                usuario.Estado);

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actor.UsuarioId,
                "ACCESOS.USUARIO.ACTUALIZAR",
                "Usuario",
                usuarioId.ToString(),
                cambioCorreo ? $"Correo: {usuario.Email} -> {email}" : "Datos actualizados");

            var actualizado = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            var roles = await _rolRepository.ListarPorUsuarioAsync(usuarioId);

            return ApiResponse<UsuarioDto>.SuccessResponse(new UsuarioDto
            {
                UsuarioId = usuarioId,
                Nombre = actualizado?.Nombre ?? request.Nombre,
                Apellido = actualizado?.Apellido,
                Email = actualizado?.Email ?? email,
                Telefono = actualizado?.Telefono,
                Estado = actualizado?.Estado ?? usuario.Estado,
                IsSuperAdmin = actualizado?.IsSuperAdmin ?? false,
                Roles = roles.Select(x => x.Name).ToList(),
            }, "Usuario actualizado correctamente");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error actualizando el usuario {UsuarioId}", usuarioId);
            return ApiResponse<UsuarioDto>.ErrorResponse("Error actualizando el usuario", [ErrorInesperado]);
        }
    }

    /// <summary>
    /// La clave de un usuario la pone y la cambia solo la administración: nadie se la cambia a sí mismo (M-10 y S-19). Si
    /// no llega una clave se genera una temporal y se devuelve una única vez, para entregársela a la persona en privado.
    /// Cierra las sesiones abiertas de esa persona.
    /// </summary>
    public async Task<ApiResponse<PasswordRestablecidaDto>> RestablecerPasswordAsync(
        int usuarioId, string? password, ActorAccesos actor)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<PasswordRestablecidaDto>.ErrorResponse("Usuario no encontrado");
            }

            var alcance = await ValidarAlcanceAsync(actor, usuario);
            if (alcance is not null) return ApiResponse<PasswordRestablecidaDto>.SinAlcance(alcance);

            var generada = string.IsNullOrWhiteSpace(password);
            var clave = generada ? GenerarPasswordTemporal() : password!.Trim();

            if (clave.Length < 8)
            {
                return ApiResponse<PasswordRestablecidaDto>.ErrorResponse("La contraseña debe tener al menos 8 caracteres");
            }

            var (hash, salt, algoritmo, iteraciones) = _passwordHasher.HashPassword(clave);
            var ok = await _usuarioRepository.ActualizarPasswordAsync(usuarioId, hash, salt, algoritmo, iteraciones);
            if (!ok)
            {
                return ApiResponse<PasswordRestablecidaDto>.ErrorResponse("No se pudo restablecer la contraseña");
            }

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actor.UsuarioId,
                "ACCESOS.USUARIO.PASSWORD.RESTABLECER",
                "Usuario",
                usuarioId.ToString(),
                generada ? "Clave temporal generada por el sistema" : "Clave definida por el administrador");

            // Con la clave nueva, las sesiones abiertas con la anterior terminan (S-11).
            await _sesiones.CerrarDeUsuariosAsync([usuarioId], MotivosCierreSesion.Clave, actor.SesionId);

            return ApiResponse<PasswordRestablecidaDto>.SuccessResponse(new PasswordRestablecidaDto
            {
                UsuarioId = usuarioId,
                Email = usuario.Email ?? string.Empty,
                PasswordTemporal = generada ? clave : null,
            }, generada
                ? "Contraseña temporal generada. Entréguesela a la persona en privado; solo se muestra una vez."
                : "Contraseña restablecida correctamente. Entréguesela a la persona en privado.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error restableciendo la contrasena del usuario {UsuarioId}", usuarioId);
            return ApiResponse<PasswordRestablecidaDto>.ErrorResponse("Error restableciendo la contraseña", [ErrorInesperado]);
        }
    }

    /// <summary>Clave temporal legible: sin caracteres que se confundan al dictarla.</summary>
    private static string GenerarPasswordTemporal()
    {
        const string letras = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string minusculas = "abcdefghijkmnopqrstuvwxyz";
        const string digitos = "23456789";
        var azar = System.Security.Cryptography.RandomNumberGenerator.Create();
        string Tomar(string fuente, int cantidad)
        {
            var bytes = new byte[cantidad];
            azar.GetBytes(bytes);
            return new string(bytes.Select(b => fuente[b % fuente.Length]).ToArray());
        }
        return $"{Tomar(letras, 2)}{Tomar(minusculas, 5)}{Tomar(digitos, 3)}!";
    }

    // ── Galerías de un usuario ─────────────────────────────────────────────────────────────────────

    public async Task<ApiResponse<List<EmpresaDto>>> ListarGaleriasPorUsuarioAsync(int usuarioId, ActorAccesos actor)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<List<EmpresaDto>>.ErrorResponse("Usuario no encontrado");
            }

            var alcance = await ValidarAlcanceAsync(actor, usuario, permitirAUnoMismo: true, soloConsulta: true);
            if (alcance is not null) return ApiResponse<List<EmpresaDto>>.SinAlcance(alcance);

            List<Empresa> empresas;
            if (usuario.IsSuperAdmin)
            {
                empresas = await _empresaRepository.ListarActivasAsync();
            }
            else
            {
                empresas = await _empresaRepository.ListarPorUsuarioAsync(usuarioId);
            }

            if (!actor.EsSuperAdmin)
            {
                var propias = (await GaleriasDelActorAsync(actor)).ToHashSet();
                empresas = empresas.Where(e => propias.Contains(e.EmpresaId)).ToList();
            }

            // S-30: qué rol tiene en cada una.
            var rolesPorGaleria = await _rolRepository.ListarRolesPorGaleriaAsync(usuarioId);
            var dtos = empresas.Select(e =>
            {
                var dto = MapEmpresa(e);
                dto.RolesDeLaPersona = rolesPorGaleria
                    .Where(x => x.EmpresaId is null || x.EmpresaId == e.EmpresaId)
                    .Select(x => x.Rol).Distinct().OrderBy(x => x).ToList();
                return dto;
            }).ToList();

            return ApiResponse<List<EmpresaDto>>.SuccessResponse(dtos);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listando galerias para usuario {UsuarioId}", usuarioId);
            return ApiResponse<List<EmpresaDto>>.ErrorResponse("Error listando galerias", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<string>> ReemplazarGaleriasDeUsuarioAsync(int usuarioId, IReadOnlyCollection<int> empresaIds, ActorAccesos actor)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<string>.ErrorResponse("Usuario no encontrado");
            }

            var alcance = await ValidarAlcanceAsync(actor, usuario);
            if (alcance is not null) return ApiResponse<string>.SinAlcance(alcance);

            if (usuario.IsSuperAdmin)
            {
                return ApiResponse<string>.ErrorResponse("No se deben administrar galerias manualmente para SuperAdmin");
            }

            var ids = empresaIds.Distinct().ToList();
            foreach (var empresaId in ids)
            {
                var empresa = await _empresaRepository.ObtenerPorIdAsync(empresaId);
                if (empresa is null || !empresa.Activo)
                {
                    return ApiResponse<string>.ErrorResponse($"Empresa invalida o inactiva: {empresaId}");
                }
            }

            if (!actor.EsSuperAdmin)
            {
                // Un administrador de galería solo da y quita las suyas: las demás galerías de esa persona se conservan.
                var propias = (await GaleriasDelActorAsync(actor)).ToHashSet();
                if (ids.Any(id => !propias.Contains(id)))
                {
                    return ApiResponse<string>.SinAlcance("Solo puede asignar galerías suyas.");
                }

                var actuales = (await _empresaRepository.ListarPorUsuarioAsync(usuarioId)).Select(e => e.EmpresaId);
                ids = actuales.Where(id => !propias.Contains(id)).Concat(ids).Distinct().ToList();
            }

            await _empresaRepository.ReemplazarEmpresasDeUsuarioAsync(usuarioId, ids);
            await AjustarRolesAGaleriasAsync(usuarioId, actor);

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actor.UsuarioId,
                "ACCESOS.USUARIO.GALERIAS.REEMPLAZAR",
                "Usuario",
                usuarioId.ToString(),
                $"EmpresaIds=[{string.Join(',', ids)}]");

            await _sesiones.CerrarDeUsuariosAsync([usuarioId], MotivosCierreSesion.Permisos, actor.SesionId);

            return ApiResponse<string>.SuccessResponse("OK", "Galerias actualizadas correctamente");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reemplazando galerias para usuario {UsuarioId}", usuarioId);
            return ApiResponse<string>.ErrorResponse("Error actualizando galerias", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<string>> AsignarGaleriaAUsuarioAsync(int usuarioId, int empresaId, ActorAccesos actor)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<string>.ErrorResponse("Usuario no encontrado");
            }

            var alcance = await ValidarAlcanceAsync(actor, usuario);
            if (alcance is not null) return ApiResponse<string>.SinAlcance(alcance);

            if (usuario.IsSuperAdmin)
            {
                return ApiResponse<string>.ErrorResponse("No se deben administrar galerias manualmente para SuperAdmin");
            }

            if (!actor.EsSuperAdmin && !(await GaleriasDelActorAsync(actor)).Contains(empresaId))
            {
                return ApiResponse<string>.SinAlcance("Solo puede asignar galerías suyas.");
            }

            var empresa = await _empresaRepository.ObtenerPorIdAsync(empresaId);
            if (empresa is null || !empresa.Activo)
            {
                return ApiResponse<string>.ErrorResponse("Empresa invalida o inactiva");
            }

            var ok = await _empresaRepository.AsignarUsuarioAEmpresaAsync(usuarioId, empresaId);
            if (!ok)
            {
                return ApiResponse<string>.ErrorResponse("No se pudo asignar galeria");
            }

            await AjustarRolesAGaleriasAsync(usuarioId, actor);

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actor.UsuarioId,
                "ACCESOS.USUARIO.GALERIA.ASIGNAR",
                "Usuario",
                usuarioId.ToString(),
                $"EmpresaId={empresaId}");

            await _sesiones.CerrarDeUsuariosAsync([usuarioId], MotivosCierreSesion.Permisos, actor.SesionId);

            return ApiResponse<string>.SuccessResponse("OK", "Galeria asignada correctamente");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error asignando galeria {EmpresaId} a usuario {UsuarioId}", empresaId, usuarioId);
            return ApiResponse<string>.ErrorResponse("Error asignando galeria", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<string>> RevocarGaleriaDeUsuarioAsync(int usuarioId, int empresaId, ActorAccesos actor)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<string>.ErrorResponse("Usuario no encontrado");
            }

            var alcance = await ValidarAlcanceAsync(actor, usuario);
            if (alcance is not null) return ApiResponse<string>.SinAlcance(alcance);

            if (usuario.IsSuperAdmin)
            {
                return ApiResponse<string>.ErrorResponse("No se deben administrar galerias manualmente para SuperAdmin");
            }

            if (!actor.EsSuperAdmin && !(await GaleriasDelActorAsync(actor)).Contains(empresaId))
            {
                return ApiResponse<string>.SinAlcance("Solo puede quitar galerías suyas.");
            }

            var ok = await _empresaRepository.RevocarUsuarioDeEmpresaAsync(usuarioId, empresaId);
            if (!ok)
            {
                return ApiResponse<string>.ErrorResponse("No se encontro la asignacion de galeria");
            }

            await AjustarRolesAGaleriasAsync(usuarioId, actor);

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actor.UsuarioId,
                "ACCESOS.USUARIO.GALERIA.REVOCAR",
                "Usuario",
                usuarioId.ToString(),
                $"EmpresaId={empresaId}");

            await _sesiones.CerrarDeUsuariosAsync([usuarioId], MotivosCierreSesion.Permisos, actor.SesionId);

            return ApiResponse<string>.SuccessResponse("OK", "Galeria revocada correctamente");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error revocando galeria {EmpresaId} a usuario {UsuarioId}", empresaId, usuarioId);
            return ApiResponse<string>.ErrorResponse("Error revocando galeria", [ErrorInesperado]);
        }
    }

    // ── Sesiones y cuentas bloqueadas ──────────────────────────────────────────────────────────────

    public async Task<ApiResponse<string>> CerrarSesionesDeUsuarioAsync(int usuarioId, ActorAccesos actor)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<string>.ErrorResponse("Usuario no encontrado");
            }

            // Un SuperAdmin puede cerrarse sus otras sesiones; un administrador de galería, solo las de su gente.
            var alcance = await ValidarAlcanceAsync(actor, usuario, permitirAUnoMismo: actor.EsSuperAdmin);
            if (alcance is not null) return ApiResponse<string>.SinAlcance(alcance);

            var cerradas = await _sesiones.CerrarDeUsuariosAsync([usuarioId], MotivosCierreSesion.Administrador, actor.SesionId);

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actor.UsuarioId,
                "ACCESOS.USUARIO.SESIONES.CERRAR",
                "Usuario",
                usuarioId.ToString(),
                $"Sesiones cerradas: {cerradas}");

            return ApiResponse<string>.SuccessResponse("OK",
                cerradas == 0 ? "No tenía sesiones abiertas." : $"Se cerró {(cerradas == 1 ? "1 sesión" : $"{cerradas} sesiones")}.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error cerrando las sesiones del usuario {UsuarioId}", usuarioId);
            return ApiResponse<string>.ErrorResponse("Error cerrando sesiones", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<string>> DesbloquearUsuarioAsync(int usuarioId, ActorAccesos actor)
    {
        try
        {
            if (!actor.EsSuperAdmin)
            {
                return ApiResponse<string>.SinAlcance("Las cuentas bloqueadas las desbloquea un SuperAdmin.");
            }

            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<string>.ErrorResponse("Usuario no encontrado");
            }

            var reiniciada = await _bloqueos.ReiniciarAsync(usuarioId);
            await _avisos.AtenderDeUsuarioAsync(usuarioId, AvisoSeguridad.TipoCuentaBloqueada, actor.UsuarioId);

            if (!reiniciada)
            {
                return ApiResponse<string>.SuccessResponse("OK", "La cuenta no estaba bloqueada.");
            }

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actor.UsuarioId,
                "ACCESOS.USUARIO.DESBLOQUEAR",
                "Usuario",
                usuarioId.ToString(),
                $"Cuenta desbloqueada: {usuario.Email}");

            return ApiResponse<string>.SuccessResponse("OK", "Cuenta desbloqueada: ya puede ingresar con su clave.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error desbloqueando al usuario {UsuarioId}", usuarioId);
            return ApiResponse<string>.ErrorResponse("Error desbloqueando la cuenta", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<List<AvisoSeguridadDto>>> ListarAvisosAsync()
    {
        try
        {
            var avisos = await _avisos.ListarPendientesAsync(50);
            return ApiResponse<List<AvisoSeguridadDto>>.SuccessResponse(avisos.Select(a => new AvisoSeguridadDto
            {
                AvisoSeguridadId = a.AvisoSeguridadId,
                Tipo = a.Tipo,
                UsuarioId = a.UsuarioId,
                Titulo = a.Titulo,
                Detalle = a.Detalle,
                FechaUtc = a.FechaUtc,
            }).ToList());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listando los avisos de seguridad");
            return ApiResponse<List<AvisoSeguridadDto>>.ErrorResponse("Error listando avisos", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<string>> AtenderAvisoAsync(int avisoId, ActorAccesos actor)
    {
        try
        {
            var ok = await _avisos.AtenderAsync(avisoId, actor.UsuarioId);
            return ok
                ? ApiResponse<string>.SuccessResponse("OK", "Aviso atendido.")
                : ApiResponse<string>.ErrorResponse("El aviso no existe o ya estaba atendido.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error atendiendo el aviso {AvisoId}", avisoId);
            return ApiResponse<string>.ErrorResponse("Error atendiendo el aviso", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<List<SesionActivaDto>>> ListarSesionesAsync()
    {
        try
        {
            var sesiones = await _sesiones.ListarActivasAsync();
            return ApiResponse<List<SesionActivaDto>>.SuccessResponse(sesiones.Select(s => new SesionActivaDto
            {
                SesionId = s.Sesion.SesionId,
                UsuarioId = s.Sesion.UsuarioId,
                Email = s.Email,
                Nombre = s.Nombre,
                Galeria = s.Galeria,
                InicioUtc = s.Sesion.InicioUtc,
                UltimaActividadUtc = s.Sesion.UltimaActividadUtc,
                ExpiraEnUtc = s.Sesion.ExpiraEnUtc,
                Ip = s.Sesion.Ip,
                Navegador = s.Sesion.Navegador,
            }).ToList());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listando las sesiones abiertas");
            return ApiResponse<List<SesionActivaDto>>.ErrorResponse("Error listando sesiones", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<string>> CerrarSesionAsync(Guid sesionId, ActorAccesos actor)
    {
        try
        {
            if (!actor.EsSuperAdmin)
            {
                return ApiResponse<string>.SinAlcance("Las sesiones abiertas las cierra un SuperAdmin.");
            }

            await _sesiones.CerrarAsync(sesionId, MotivosCierreSesion.Administrador);
            await _auditoriaSeguridadRepository.RegistrarAsync(
                actor.UsuarioId, "ACCESOS.SESION.CERRAR", "Sesion", sesionId.ToString(), null);
            return ApiResponse<string>.SuccessResponse("OK", "Sesión cerrada.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error cerrando la sesión {SesionId}", sesionId);
            return ApiResponse<string>.ErrorResponse("Error cerrando la sesión", [ErrorInesperado]);
        }
    }

    // ── Reglas de alcance y de SuperAdmin ──────────────────────────────────────────────────────────

    /// <summary>
    /// Las galerías que administra quien hace el cambio: solo aquellas donde tiene el rol AdminGaleria (o SuperAdmin). Con
    /// roles por galería, tener una galería no basta: quien es administrador en una y cobrador en otra no administra a la
    /// gente de la segunda (si contaran todas, desde la primera podría cambiarle la clave a un administrador de la segunda).
    /// </summary>
    private async Task<List<int>> GaleriasDelActorAsync(ActorAccesos actor)
    {
        if (actor.UsuarioId is null) return [];
        var administradas = new List<int>();
        foreach (var empresa in await _empresaRepository.ListarPorUsuarioAsync(actor.UsuarioId.Value))
        {
            var roles = await _rolRepository.ListarPorUsuarioEnGaleriaAsync(actor.UsuarioId.Value, empresa.EmpresaId);
            if (roles.Any(r => ReglasAlcanceGalerias.EsRolQueAdministra(r.Name))) administradas.Add(empresa.EmpresaId);
        }

        return administradas;
    }

    /// <summary>
    /// S-30: en qué galería se da o se quita un rol. En la galería en la que trabaja quien hace el cambio, si la persona
    /// trabaja ahí; si no, en la única galería de la persona que puede administrar. Sin galerías (solo el SuperAdmin llega
    /// aquí) el rol vale en todas, como antes. Con varias posibles, se pide entrar a la galería del cambio.
    /// </summary>
    private async Task<(int? Galeria, string? SinAlcance, string? Error)> GaleriaDelCambioDeRolAsync(ActorAccesos actor, Usuario destino)
    {
        var delDestino = (await _empresaRepository.ListarPorUsuarioAsync(destino.UsuarioId)).Select(e => e.EmpresaId).ToList();
        if (delDestino.Count == 0)
        {
            return actor.EsSuperAdmin ? (null, null, null) : (null, ReglasAlcanceGalerias.MensajeSinGaleriaPropia, null);
        }

        var posibles = actor.EsSuperAdmin
            ? delDestino
            : delDestino.Intersect(await GaleriasDelActorAsync(actor)).ToList();

        if (actor.EmpresaId is int actual && posibles.Contains(actual)) return (actual, null, null);
        if (posibles.Count == 1) return (posibles[0], null, null);
        if (posibles.Count == 0) return (null, ReglasAlcanceGalerias.MensajeSinGaleriaPropia, null);
        return (null, null, ReglasAlcanceGalerias.MensajeElegirGaleria);
    }

    /// <summary>Después de cambiarle las galerías a alguien: sin roles en las que ya no tiene y con rol en las nuevas.</summary>
    private async Task AjustarRolesAGaleriasAsync(int usuarioId, ActorAccesos actor)
    {
        var galerias = (await _empresaRepository.ListarPorUsuarioAsync(usuarioId)).Select(e => e.EmpresaId).ToList();
        await _rolRepository.AjustarRolesAGaleriasAsync(usuarioId, galerias, actor.EmpresaId);
    }

    private async Task<bool> EsSuperAdminAsync(Usuario usuario)
    {
        if (usuario.IsSuperAdmin) return true;
        return (await _rolRepository.ListarPorUsuarioAsync(usuario.UsuarioId)).Any(r => ReglasSuperAdmin.EsElRolSuperAdmin(r.Name));
    }

    /// <summary>
    /// null si <paramref name="actor"/> puede cambiar a ese usuario. Un SuperAdmin puede con todos; un administrador de
    /// galería solo con quien trabaja únicamente en galerías suyas (S-29/S-30: el rol vale en todas las galerías de la
    /// persona, así que tocarla es tocarla también en las ajenas), y nunca con un SuperAdmin ni con él mismo (eso lo hace un
    /// SuperAdmin). Con <paramref name="soloConsulta"/> basta con que comparta una galería: es para ver, no para cambiar.
    /// </summary>
    private async Task<string?> ValidarAlcanceAsync(
        ActorAccesos actor, Usuario destino, bool permitirAUnoMismo = false, bool soloConsulta = false)
    {
        if (actor.EsSuperAdmin) return null;
        if (actor.UsuarioId is null) return "No se pudo saber quién hace el cambio.";
        if (await EsSuperAdminAsync(destino)) return "Un SuperAdmin solo lo administra otro SuperAdmin.";
        if (actor.UsuarioId == destino.UsuarioId)
        {
            return permitirAUnoMismo ? null : "No puede cambiar su propio usuario: pídaselo a un SuperAdmin.";
        }

        var propias = (await GaleriasDelActorAsync(actor)).ToHashSet();
        var delDestino = (await _empresaRepository.ListarPorUsuarioAsync(destino.UsuarioId)).Select(e => e.EmpresaId).ToList();
        if (soloConsulta)
        {
            return delDestino.Any(propias.Contains) ? null : ReglasAlcanceGalerias.MensajeSinGaleriaPropia;
        }

        return ReglasAlcanceGalerias.Motivo(propias, delDestino);
    }

    // La lista va como arreglo en appsettings.json o, en el servidor, en una sola variable de entorno
    // (Seguridad__SuperAdminsPermitidos) con los correos separados por coma o punto y coma.
    private IReadOnlyCollection<string> CorreosSuperAdminPermitidos()
    {
        var lista = _configuration.GetSection("Seguridad:SuperAdminsPermitidos");
        return lista.GetChildren()
            .Select(c => c.Value)
            .Append(lista.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .SelectMany(v => v!.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToList();
    }

    private async Task<string?> MotivoParaNoDarSuperAdminAsync(string? correo, bool yaTieneElRol)
    {
        var actuales = await _control.ContarSuperAdminsAsync(soloActivas: false);
        return ReglasSuperAdmin.MotivoParaNoDarElRol(correo, yaTieneElRol, actuales, CorreosSuperAdminPermitidos());
    }

    /// <summary>Siempre tiene que quedar al menos un SuperAdmin activo: quien lo sería si no se hace este cambio no puede irse.</summary>
    private async Task<string?> MotivoParaNoQuedarSinSuperAdminAsync(Usuario destino)
    {
        var esActivo = string.Equals(destino.Estado?.Trim(), "Activo", StringComparison.OrdinalIgnoreCase);
        if (!esActivo) return null;

        var activos = await _control.ContarSuperAdminsAsync(soloActivas: true);
        return activos <= 1 ? "Tiene que quedar al menos un SuperAdmin activo." : null;
    }

    private static EmpresaDto MapEmpresa(Empresa e) => new()
    {
        EmpresaId = e.EmpresaId,
        RazonSocial = e.RazonSocial,
        NombreComercial = e.NombreComercial,
        Ruc = e.Ruc,
        Direccion = e.Direccion,
        Telefono = e.Telefono,
        Email = e.Email,
        Logo = FotoGaleria.UrlPublica(e.EmpresaId, e.Logo)
    };

    // ── Matriz y auditoría (solo SuperAdmin) ───────────────────────────────────────────────────────

    public async Task<ApiResponse<List<RolMatrizDto>>> ObtenerMatrizModulosAsync()
    {
        try
        {
            var roles = await _rolRepository.ListarAsync();
            var catalogo = await _moduloRepository.ListarCatalogoAsync();
            var todosIds = catalogo.Select(x => x.ModuloId).Distinct().ToList();
            // Una sola consulta para todos los roles (antes, una conexión por rol y en paralelo).
            var porRol = await _moduloRepository.ListarModuloIdsDeTodosLosRolesAsync();

            var resultado = roles.Select(rol =>
            {
                var esSuperAdmin = ReglasSuperAdmin.EsElRolSuperAdmin(rol.Name);
                var moduloIds = esSuperAdmin
                    ? todosIds
                    : (porRol.TryGetValue(rol.RoleId, out var ids) ? ids.Distinct().ToList() : []);

                return new RolMatrizDto
                {
                    RolId = rol.RoleId,
                    Nombre = rol.Name,
                    Descripcion = rol.Description,
                    IsSuperAdmin = esSuperAdmin,
                    ModuloIds = moduloIds
                };
            }).ToList();

            return ApiResponse<List<RolMatrizDto>>.SuccessResponse(resultado);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error obteniendo matriz de modulos por rol");
            return ApiResponse<List<RolMatrizDto>>.ErrorResponse("Error obteniendo matriz", [ErrorInesperado]);
        }
    }

    /// <summary>
    /// S-33: el administrador de una galería ve qué se hizo con los accesos de su personal (quién y cuándo), aunque lo haya
    /// hecho un SuperAdmin. Es consulta: basta con que la persona trabaje en una de sus galerías.
    /// </summary>
    public async Task<ApiResponse<List<AuditoriaSeguridadDto>>> ListarHistorialDeUsuarioAsync(int usuarioId, ActorAccesos actor)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null) return ApiResponse<List<AuditoriaSeguridadDto>>.ErrorResponse("Usuario no encontrado");

            var alcance = await ValidarAlcanceAsync(actor, usuario, permitirAUnoMismo: true, soloConsulta: true);
            if (alcance is not null) return ApiResponse<List<AuditoriaSeguridadDto>>.SinAlcance(alcance);

            var filas = await _auditoriaSeguridadRepository.ListarDeEntidadAsync("Usuario", usuarioId.ToString(), 200);
            var nombres = new Dictionary<int, string>();
            foreach (var id in filas.Where(f => f.actorUsuarioId.HasValue).Select(f => f.actorUsuarioId!.Value).Distinct())
            {
                var actorUsuario = await _usuarioRepository.ObtenerPorIdAsync(id);
                if (actorUsuario is not null)
                    nombres[id] = $"{actorUsuario.Nombre} {actorUsuario.Apellido}".Trim() + $" ({actorUsuario.Email})";
            }

            var data = filas.Select(x => new AuditoriaSeguridadDto
            {
                AuditoriaSeguridadId = x.id,
                ActorUsuarioId = x.actorUsuarioId,
                ActorNombre = x.actorUsuarioId is { } a && nombres.TryGetValue(a, out var n) ? n : null,
                Accion = x.accion,
                Entidad = x.entidad,
                EntidadId = x.entidadId,
                Detalle = x.detalle,
                FechaUtc = x.fechaUtc,
            }).ToList();
            return ApiResponse<List<AuditoriaSeguridadDto>>.SuccessResponse(data);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listando el historial de accesos de {UsuarioId}", usuarioId);
            return ApiResponse<List<AuditoriaSeguridadDto>>.ErrorResponse("Error listando el historial", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<List<AuditoriaSeguridadDto>>> ListarAuditoriaAsync(
        int? actorUsuarioId = null,
        string? accion = null,
        DateTime? desdeUtc = null,
        DateTime? hastaUtc = null,
        int take = 100)
    {
        try
        {
            var auditoria = await _auditoriaSeguridadRepository.ListarAsync(actorUsuarioId, accion, desdeUtc, hastaUtc, take);

            var data = auditoria.Select(x => new AuditoriaSeguridadDto
            {
                AuditoriaSeguridadId = x.id,
                ActorUsuarioId = x.actorUsuarioId,
                Accion = x.accion,
                Entidad = x.entidad,
                EntidadId = x.entidadId,
                Detalle = x.detalle,
                FechaUtc = x.fechaUtc
            }).ToList();

            return ApiResponse<List<AuditoriaSeguridadDto>>.SuccessResponse(data);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listando auditoria de seguridad");
            return ApiResponse<List<AuditoriaSeguridadDto>>.ErrorResponse("Error listando auditoria", [ErrorInesperado]);
        }
    }
}
