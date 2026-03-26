using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Interfaces.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using Microsoft.Extensions.Logging;

namespace GaleriaApi.Application.Services.Auth;

public sealed class AccesosService : IAccesosService
{
    private static readonly HashSet<string> EstadosValidos = ["Activo", "Inactivo", "Eliminado"];

    private readonly IRolRepository _rolRepository;
    private readonly IUsuarioRepository _usuarioRepository;
    private readonly IEmpresaRepository _empresaRepository;
    private readonly IAuditoriaSeguridadRepository _auditoriaSeguridadRepository;
    private readonly ILogger<AccesosService> _logger;

    public AccesosService(
        IRolRepository rolRepository,
        IUsuarioRepository usuarioRepository,
        IEmpresaRepository empresaRepository,
        IAuditoriaSeguridadRepository auditoriaSeguridadRepository,
        ILogger<AccesosService> logger)
    {
        _rolRepository = rolRepository;
        _usuarioRepository = usuarioRepository;
        _empresaRepository = empresaRepository;
        _auditoriaSeguridadRepository = auditoriaSeguridadRepository;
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
                IsSystemRole = x.IsSystemRole
            }).ToList();

            return ApiResponse<List<RolAccesoDto>>.SuccessResponse(data);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listando roles de accesos");
            return ApiResponse<List<RolAccesoDto>>.ErrorResponse("Error listando roles", [ex.Message]);
        }
    }

    public async Task<ApiResponse<List<UsuarioDto>>> ListarUsuariosAsync()
    {
        try
        {
            var usuarios = await _usuarioRepository.ListarAsync();
            var resultado = new List<UsuarioDto>(usuarios.Count);

            foreach (var usuario in usuarios)
            {
                var roles = await _rolRepository.ListarPorUsuarioAsync(usuario.UsuarioId);
                var isSuperAdminByRole = roles.Any(r => string.Equals(r.Name, "SuperAdmin", StringComparison.OrdinalIgnoreCase));

                resultado.Add(new UsuarioDto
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
                    Roles = roles.Select(r => r.Name).ToList()
                });
            }

            return ApiResponse<List<UsuarioDto>>.SuccessResponse(resultado);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listando usuarios de accesos");
            return ApiResponse<List<UsuarioDto>>.ErrorResponse("Error listando usuarios", [ex.Message]);
        }
    }

    public async Task<ApiResponse<string>> AsignarRolAUsuarioAsync(int usuarioId, int rolId, int? actorUsuarioId = null)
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
            return ApiResponse<string>.ErrorResponse("Error asignando rol", [ex.Message]);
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
            return ApiResponse<string>.ErrorResponse("Error revocando rol", [ex.Message]);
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
            return ApiResponse<string>.ErrorResponse("Error actualizando estado", [ex.Message]);
        }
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
            return ApiResponse<List<EmpresaDto>>.ErrorResponse("Error listando galerias", [ex.Message]);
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
            return ApiResponse<string>.ErrorResponse("Error actualizando galerias", [ex.Message]);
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
            return ApiResponse<string>.ErrorResponse("Error asignando galeria", [ex.Message]);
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
            return ApiResponse<string>.ErrorResponse("Error revocando galeria", [ex.Message]);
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
            return ApiResponse<List<AuditoriaSeguridadDto>>.ErrorResponse("Error listando auditoria", [ex.Message]);
        }
    }
}
