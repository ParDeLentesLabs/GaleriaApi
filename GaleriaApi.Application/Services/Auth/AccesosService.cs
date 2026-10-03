using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Interfaces.Auth;
using GaleriaApi.Application.Interfaces.Security;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using Microsoft.Extensions.Logging;

namespace GaleriaApi.Application.Services.Auth;

public sealed class AccesosService : IAccesosService
{
    private static readonly HashSet<string> EstadosValidos = ["Activo", "Inactivo", "Eliminado"];

    private readonly IRolRepository _rolRepository;
    private readonly IUsuarioRepository _usuarioRepository;
    private readonly IEmpresaRepository _empresaRepository;
    private readonly IModuloRepository _moduloRepository;
    private readonly IAuditoriaSeguridadRepository _auditoriaSeguridadRepository;
    private readonly IPasswordHasher _passwordHasher;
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
        ILogger<AccesosService> logger)
    {
        _rolRepository = rolRepository;
        _usuarioRepository = usuarioRepository;
        _empresaRepository = empresaRepository;
        _moduloRepository = moduloRepository;
        _auditoriaSeguridadRepository = auditoriaSeguridadRepository;
        _passwordHasher = passwordHasher;
        _logger = logger;
    }

    public async Task<ApiResponse<List<RolAccesoDto>>> ListarRolesAsync()
    {
        try
        {
            var roles = await _rolRepository.ListarAsync();
            var data = roles.Select(x => new RolAccesoDto
            {
                RoleId = x.RoleId,
                Name = x.Name,
                Description = x.Description,
                IsSystemRole = x.IsSystemRole,
                Activo = x.Activo,
                SoloLectura = x.SoloLectura,
            }).ToList();

            return ApiResponse<List<RolAccesoDto>>.SuccessResponse(data);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listando roles de accesos");
            return ApiResponse<List<RolAccesoDto>>.ErrorResponse("Error listando roles", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<List<UsuarioDto>>> ListarUsuariosAsync()
    {
        try
        {
            var usuarios = await _usuarioRepository.ListarAsync();

            // Una sola consulta con todos los pares usuario-rol: antes se preguntaba
            // usuario por usuario y la pantalla tardaba segundos en abrir.
            var rolesPorUsuario = await _rolRepository.ListarRolesDeTodosAsync();

            var resultado = usuarios.Select(usuario =>
            {
                var roles = rolesPorUsuario.TryGetValue(usuario.UsuarioId, out var r) ? r : [];
                var isSuperAdminByRole = roles.Any(n => string.Equals(n, "SuperAdmin", StringComparison.OrdinalIgnoreCase));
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
                    Roles = roles.ToList()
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

    public async Task<ApiResponse<List<EmpresaDto>>> ListarEmpresasActivasAsync()
    {
        try
        {
            var empresas = await _empresaRepository.ListarActivasAsync();
            var data = empresas.Select(e => new EmpresaDto
            {
                EmpresaId = e.EmpresaId,
                RazonSocial = e.RazonSocial,
                NombreComercial = e.NombreComercial,
                Ruc = e.Ruc,
                Direccion = e.Direccion,
                Telefono = e.Telefono,
                Email = e.Email,
                Logo = e.Logo
            }).ToList();

            return ApiResponse<List<EmpresaDto>>.SuccessResponse(data);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listando empresas activas");
            return ApiResponse<List<EmpresaDto>>.ErrorResponse("Error listando empresas", [ErrorInesperado]);
        }
    }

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

            if (string.Equals(rol.Name, "SuperAdmin", StringComparison.OrdinalIgnoreCase))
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

    public async Task<ApiResponse<string>> ReemplazarModulosPorRolAsync(int rolId, IReadOnlyCollection<int> moduloIds, int? actorUsuarioId = null)
    {
        try
        {
            var rol = await _rolRepository.ObtenerPorIdAsync(rolId);
            if (rol is null)
            {
                return ApiResponse<string>.ErrorResponse("Rol no encontrado");
            }

            if (string.Equals(rol.Name, "SuperAdmin", StringComparison.OrdinalIgnoreCase))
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
                actorUsuarioId,
                "ACCESOS.ROL.MODULOS.REEMPLAZAR",
                "Rol",
                rolId.ToString(),
                $"ModuloIds=[{string.Join(',', ids)}]");

            return ApiResponse<string>.SuccessResponse("OK", "Visibilidad de modulos actualizada para el rol");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reemplazando modulos para rol {RolId}", rolId);
            return ApiResponse<string>.ErrorResponse("Error actualizando visibilidad de modulos", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<UsuarioDto>> CrearUsuarioAsync(CrearUsuarioAccesoRequestDto request, int? actorUsuarioId = null)
    {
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

            var isSuperAdminRole = string.Equals(rol.Name, "SuperAdmin", StringComparison.OrdinalIgnoreCase);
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

            await _rolRepository.AsignarRolAUsuarioAsync(usuarioId, request.RolId);

            if (!isSuperAdminRole)
            {
                await _empresaRepository.ReemplazarEmpresasDeUsuarioAsync(usuarioId, empresaIds);
            }

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actorUsuarioId,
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
    }

    public async Task<ApiResponse<string>> AsignarRolAUsuarioAsync(int usuarioId, int rolId, int? actorUsuarioId = null)
    {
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

            if (usuario.IsProtectedSystemUser && !string.Equals(rol.Name, "SuperAdmin", StringComparison.OrdinalIgnoreCase))
            {
                return ApiResponse<string>.ErrorResponse("El usuario protegido solo puede mantener rol SuperAdmin");
            }

            await _rolRepository.AsignarRolAUsuarioAsync(usuarioId, rolId);

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actorUsuarioId,
                "ACCESOS.USUARIO.ROL.ASIGNAR",
                "Usuario",
                usuarioId.ToString(),
                $"RolId={rolId}");

            return ApiResponse<string>.SuccessResponse("OK", "Rol asignado correctamente");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error asignando rol a usuario {UsuarioId}", usuarioId);
            return ApiResponse<string>.ErrorResponse("Error asignando rol", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<string>> RevocarRolDeUsuarioAsync(int usuarioId, int rolId, int? actorUsuarioId = null)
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

            var rolesActuales = await _rolRepository.ListarPorUsuarioAsync(usuarioId);
            var roleExists = rolesActuales.Any(r => r.RoleId == rolId);
            if (!roleExists)
            {
                return ApiResponse<string>.ErrorResponse("El usuario no tiene asignado ese rol");
            }

            var esSuperAdmin = string.Equals(rol.Name, "SuperAdmin", StringComparison.OrdinalIgnoreCase);
            if (usuario.IsProtectedSystemUser && esSuperAdmin)
            {
                return ApiResponse<string>.ErrorResponse("No se puede revocar rol SuperAdmin a un usuario protegido");
            }

            var ok = await _rolRepository.RevocarRolDeUsuarioAsync(usuarioId, rolId);
            if (!ok)
            {
                return ApiResponse<string>.ErrorResponse("No se pudo revocar el rol");
            }

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actorUsuarioId,
                "ACCESOS.USUARIO.ROL.REVOCAR",
                "Usuario",
                usuarioId.ToString(),
                $"RolId={rolId}");

            return ApiResponse<string>.SuccessResponse("OK", "Rol revocado correctamente");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error revocando rol {RolId} a usuario {UsuarioId}", rolId, usuarioId);
            return ApiResponse<string>.ErrorResponse("Error revocando rol", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<string>> ActualizarEstadoUsuarioAsync(int usuarioId, string estado, int? actorUsuarioId = null)
    {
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

            if (usuario.IsProtectedSystemUser && !string.Equals(estado, "Activo", StringComparison.OrdinalIgnoreCase))
            {
                return ApiResponse<string>.ErrorResponse("No se puede desactivar/eliminar el usuario protegido");
            }

            var actualizado = await _usuarioRepository.ActualizarEstadoAsync(usuarioId, estado);
            if (!actualizado)
            {
                return ApiResponse<string>.ErrorResponse("No se pudo actualizar el estado");
            }

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actorUsuarioId,
                "ACCESOS.USUARIO.ESTADO.ACTUALIZAR",
                "Usuario",
                usuarioId.ToString(),
                $"Estado={estado}");

            return ApiResponse<string>.SuccessResponse("OK", "Estado actualizado correctamente");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error actualizando estado para usuario {UsuarioId}", usuarioId);
            return ApiResponse<string>.ErrorResponse("Error actualizando estado", [ErrorInesperado]);
        }
    }

    /// <summary>
    /// Corrige los datos de un usuario. Hasta ahora un nombre mal escrito quedaba mal
    /// para siempre y un cambio de correo obligaba a crear otra cuenta, perdiendo el
    /// historial de esa persona.
    /// </summary>
    public async Task<ApiResponse<UsuarioDto>> ActualizarUsuarioAsync(
        int usuarioId, ActualizarUsuarioRequestDto request, int? actorUsuarioId = null)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<UsuarioDto>.ErrorResponse("Usuario no encontrado");
            }

            var email = request.Email.Trim();
            var emailNormalizado = email.ToUpperInvariant();

            if (await _usuarioRepository.ExisteOtroConEmailAsync(usuarioId, emailNormalizado))
            {
                return ApiResponse<UsuarioDto>.ErrorResponse("Ya existe otro usuario con ese correo");
            }

            // El correo es con lo que se inicia sesion: cambiarlo se audita aparte.
            var cambioCorreo = !string.Equals(usuario.Email, email, StringComparison.OrdinalIgnoreCase);

            await _usuarioRepository.ActualizarAsync(
                usuarioId,
                request.Nombre.Trim(),
                request.Apellido?.Trim(),
                email,
                usuario.NombreUsuario,
                request.Telefono?.Trim(),
                usuario.Estado);

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actorUsuarioId,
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
    /// Restablecimiento por el administrador supremo. Si no llega una clave se genera
    /// una temporal y se devuelve una unica vez, para entregarsela a la persona.
    /// </summary>
    public async Task<ApiResponse<PasswordRestablecidaDto>> RestablecerPasswordAsync(
        int usuarioId, string? password, int? actorUsuarioId = null)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<PasswordRestablecidaDto>.ErrorResponse("Usuario no encontrado");
            }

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
                actorUsuarioId,
                "ACCESOS.USUARIO.PASSWORD.RESTABLECER",
                "Usuario",
                usuarioId.ToString(),
                generada ? "Clave temporal generada por el sistema" : "Clave definida por el administrador");

            return ApiResponse<PasswordRestablecidaDto>.SuccessResponse(new PasswordRestablecidaDto
            {
                UsuarioId = usuarioId,
                Email = usuario.Email ?? string.Empty,
                PasswordTemporal = generada ? clave : null,
            }, generada
                ? "Contraseña temporal generada. Entréguesela a la persona; solo se muestra una vez."
                : "Contraseña restablecida correctamente.");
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

    public async Task<ApiResponse<List<EmpresaDto>>> ListarGaleriasPorUsuarioAsync(int usuarioId)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<List<EmpresaDto>>.ErrorResponse("Usuario no encontrado");
            }

            List<Domain.Entities.Auth.Empresa> empresas;
            if (usuario.IsSuperAdmin)
            {
                empresas = await _empresaRepository.ListarActivasAsync();
            }
            else
            {
                empresas = await _empresaRepository.ListarPorUsuarioAsync(usuarioId);
            }

            var dto = empresas.Select(e => new EmpresaDto
            {
                EmpresaId = e.EmpresaId,
                RazonSocial = e.RazonSocial,
                NombreComercial = e.NombreComercial,
                Ruc = e.Ruc,
                Direccion = e.Direccion,
                Telefono = e.Telefono,
                Email = e.Email,
                Logo = e.Logo
            }).ToList();

            return ApiResponse<List<EmpresaDto>>.SuccessResponse(dto);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listando galerias para usuario {UsuarioId}", usuarioId);
            return ApiResponse<List<EmpresaDto>>.ErrorResponse("Error listando galerias", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<string>> ReemplazarGaleriasDeUsuarioAsync(int usuarioId, IReadOnlyCollection<int> empresaIds, int? actorUsuarioId = null)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<string>.ErrorResponse("Usuario no encontrado");
            }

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

            await _empresaRepository.ReemplazarEmpresasDeUsuarioAsync(usuarioId, ids);

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actorUsuarioId,
                "ACCESOS.USUARIO.GALERIAS.REEMPLAZAR",
                "Usuario",
                usuarioId.ToString(),
                $"EmpresaIds=[{string.Join(',', ids)}]");

            return ApiResponse<string>.SuccessResponse("OK", "Galerias actualizadas correctamente");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reemplazando galerias para usuario {UsuarioId}", usuarioId);
            return ApiResponse<string>.ErrorResponse("Error actualizando galerias", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<string>> AsignarGaleriaAUsuarioAsync(int usuarioId, int empresaId, int? actorUsuarioId = null)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<string>.ErrorResponse("Usuario no encontrado");
            }

            if (usuario.IsSuperAdmin)
            {
                return ApiResponse<string>.ErrorResponse("No se deben administrar galerias manualmente para SuperAdmin");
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

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actorUsuarioId,
                "ACCESOS.USUARIO.GALERIA.ASIGNAR",
                "Usuario",
                usuarioId.ToString(),
                $"EmpresaId={empresaId}");

            return ApiResponse<string>.SuccessResponse("OK", "Galeria asignada correctamente");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error asignando galeria {EmpresaId} a usuario {UsuarioId}", empresaId, usuarioId);
            return ApiResponse<string>.ErrorResponse("Error asignando galeria", [ErrorInesperado]);
        }
    }

    public async Task<ApiResponse<string>> RevocarGaleriaDeUsuarioAsync(int usuarioId, int empresaId, int? actorUsuarioId = null)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<string>.ErrorResponse("Usuario no encontrado");
            }

            if (usuario.IsSuperAdmin)
            {
                return ApiResponse<string>.ErrorResponse("No se deben administrar galerias manualmente para SuperAdmin");
            }

            var ok = await _empresaRepository.RevocarUsuarioDeEmpresaAsync(usuarioId, empresaId);
            if (!ok)
            {
                return ApiResponse<string>.ErrorResponse("No se encontro la asignacion de galeria");
            }

            await _auditoriaSeguridadRepository.RegistrarAsync(
                actorUsuarioId,
                "ACCESOS.USUARIO.GALERIA.REVOCAR",
                "Usuario",
                usuarioId.ToString(),
                $"EmpresaId={empresaId}");

            return ApiResponse<string>.SuccessResponse("OK", "Galeria revocada correctamente");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error revocando galeria {EmpresaId} a usuario {UsuarioId}", empresaId, usuarioId);
            return ApiResponse<string>.ErrorResponse("Error revocando galeria", [ErrorInesperado]);
        }
    }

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
                var esSuperAdmin = string.Equals(rol.Name, "SuperAdmin", StringComparison.OrdinalIgnoreCase);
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
