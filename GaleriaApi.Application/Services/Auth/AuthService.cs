using System.Text.Encodings.Web;
using System.Text.Json;
using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Interfaces.Auth;
using GaleriaApi.Application.Interfaces.Security;
using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using Google.Apis.Auth;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace GaleriaApi.Application.Services.Auth;

public sealed class AuthService : IAuthService
{
    private readonly IUsuarioRepository _usuarioRepository;

    /// <summary>
    /// Lo que ve el usuario cuando algo falla sin un motivo previsto: el detalle (con nombres de la base, de las tablas o de
    /// las clases) queda en el log y no en la respuesta (F-06 del CODIGO 123).
    /// </summary>
    private const string ErrorInesperado =
        "No se pudo completar por un error del servidor (quedó registrado). Inténtelo de nuevo; si sigue, avise a la administración.";
    private readonly IRolRepository _rolRepository;
    private readonly IModuloRepository _moduloRepository;
    private readonly IEmpresaRepository _empresaRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenGenerator _tokenGenerator;
    // Tildes y eñes tal cual en la auditoría («contraseña incorrecta»), no como ñ: el detalle se
    // muestra como texto en Accesos y en el monitor, nunca se inserta como HTML.
    private static readonly JsonSerializerOptions JsonAuditoria = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly IAuditoriaSeguridadRepository _auditoria;
    private readonly ILogger<AuthService> _logger;
    private readonly string? _googleClientId;

    public AuthService(
        IUsuarioRepository usuarioRepository,
        IRolRepository rolRepository,
        IModuloRepository moduloRepository,
        IEmpresaRepository empresaRepository,
        IPasswordHasher passwordHasher,
        IJwtTokenGenerator tokenGenerator,
        IAuditoriaSeguridadRepository auditoria,
        ILogger<AuthService> logger,
        IConfiguration configuration)
    {
        _usuarioRepository = usuarioRepository;
        _rolRepository = rolRepository;
        _moduloRepository = moduloRepository;
        _empresaRepository = empresaRepository;
        _passwordHasher = passwordHasher;
        _tokenGenerator = tokenGenerator;
        _auditoria = auditoria;
        _logger = logger;
        _googleClientId = configuration["GoogleAuth:ClientId"];
    }

    public async Task<LoginResponseDto> LoginAsync(LoginRequestDto request, string? ip = null)
    {
        try
        {
            var emailNormalizado = request.EmailOrUsername.ToUpperInvariant();
            var usuario = await _usuarioRepository.ObtenerPorEmailONombreUsuarioAsync(emailNormalizado, request.EmailOrUsername);

            if (usuario is null)
            {
                _logger.LogWarning("Intento de login fallido: usuario no encontrado - {EmailOrUsername}", request.EmailOrUsername);
                await AuditarIngresoAsync("LOGIN", null, request.EmailOrUsername, ip, "usuario inexistente");
                return new LoginResponseDto { Success = false };
            }

            if (usuario.PasswordHash is null || usuario.PasswordSalt is null)
            {
                _logger.LogWarning("Usuario {UsuarioId} sin credenciales configuradas", usuario.UsuarioId);
                await AuditarIngresoAsync("LOGIN", usuario.UsuarioId, usuario.Email, ip, "no tiene contraseña (entra con Google)");
                return new LoginResponseDto { Success = false };
            }

            var isPasswordValid = _passwordHasher.VerifyPassword(
                request.Password,
                usuario.PasswordHash,
                usuario.PasswordSalt,
                usuario.Iteraciones);

            if (!isPasswordValid)
            {
                _logger.LogWarning("Intento de login fallido: contrasena incorrecta - {UsuarioId}", usuario.UsuarioId);
                await AuditarIngresoAsync("LOGIN", usuario.UsuarioId, usuario.Email, ip, "contraseña incorrecta");
                return new LoginResponseDto { Success = false };
            }

            // Se mira después de la clave: así la respuesta no dice qué cuentas están dadas de baja.
            if (!EstaActivo(usuario))
            {
                _logger.LogWarning("Intento de login de un usuario no activo - {UsuarioId} ({Estado})", usuario.UsuarioId, usuario.Estado);
                await AuditarIngresoAsync("LOGIN", usuario.UsuarioId, usuario.Email, ip, MotivoNoActivo(usuario));
                return new LoginResponseDto { Success = false };
            }

            var empresas = await _empresaRepository.ListarPorUsuarioAsync(usuario.UsuarioId);
            if (empresas.Count == 0)
            {
                await AuditarIngresoAsync("LOGIN", usuario.UsuarioId, usuario.Email, ip, "sin galería asignada");
                return new LoginResponseDto { Success = false };
            }

            var (preToken, preTokenExpiration) = _tokenGenerator.GeneratePreAuthToken(usuario);
            await AuditarIngresoAsync("LOGIN", usuario.UsuarioId, usuario.Email, ip, null);

            return new LoginResponseDto
            {
                Success = true,
                Token = preToken,
                TokenExpiration = preTokenExpiration,
                Email = usuario.Email
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error durante login");
            await AuditarIngresoAsync("LOGIN", null, request.EmailOrUsername, ip, "error del servidor");
            return new LoginResponseDto { Success = false };
        }
    }

    public async Task<LoginResponseDto> GoogleLoginAsync(GoogleLoginRequestDto request, string? ip = null)
    {
        if (string.IsNullOrWhiteSpace(request.Credential))
        {
            await AuditarIngresoAsync("GOOGLE", null, null, ip, "sin credencial de Google");
            return new LoginResponseDto { Success = false };
        }

        if (string.IsNullOrWhiteSpace(_googleClientId))
        {
            _logger.LogWarning("GoogleAuth ClientId no configurado");
            await AuditarIngresoAsync("GOOGLE", null, null, ip, "Google no está configurado en el servidor");
            return new LoginResponseDto { Success = false };
        }

        GoogleJsonWebSignature.Payload payload;
        try
        {
            payload = await GoogleJsonWebSignature.ValidateAsync(
                request.Credential,
                new GoogleJsonWebSignature.ValidationSettings
                {
                    Audience = [_googleClientId]
                });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Token de Google invalido");
            await AuditarIngresoAsync("GOOGLE", null, null, ip, "token de Google inválido");
            return new LoginResponseDto { Success = false };
        }

        if (payload.EmailVerified != true)
        {
            _logger.LogWarning("Token de Google sin email verificado");
            await AuditarIngresoAsync("GOOGLE", null, payload.Email, ip, "correo de Google sin verificar");
            return new LoginResponseDto { Success = false };
        }

        var email = payload.Email?.Trim();
        if (string.IsNullOrWhiteSpace(email))
        {
            await AuditarIngresoAsync("GOOGLE", null, null, ip, "Google no envió el correo");
            return new LoginResponseDto { Success = false };
        }

        var emailNormalizado = email.ToUpperInvariant();
        var usuario = await _usuarioRepository.ObtenerPorEmailONombreUsuarioAsync(emailNormalizado, email);

        if (usuario is null)
        {
            _logger.LogWarning("Login Google sin usuario local: {Email}", email);
            await AuditarIngresoAsync("GOOGLE", null, email, ip, "no tiene usuario en Galería");
            return new LoginResponseDto { Success = false };
        }

        if (!EstaActivo(usuario))
        {
            _logger.LogWarning("Login Google de un usuario no activo - {UsuarioId} ({Estado})", usuario.UsuarioId, usuario.Estado);
            await AuditarIngresoAsync("GOOGLE", usuario.UsuarioId, usuario.Email ?? email, ip, MotivoNoActivo(usuario));
            return new LoginResponseDto { Success = false };
        }

        var empresas = await _empresaRepository.ListarPorUsuarioAsync(usuario.UsuarioId);
        if (empresas.Count == 0)
        {
            await AuditarIngresoAsync("GOOGLE", usuario.UsuarioId, usuario.Email ?? email, ip, "sin galería asignada");
            return new LoginResponseDto { Success = false };
        }

        var (preToken, preTokenExpiration) = _tokenGenerator.GeneratePreAuthToken(usuario);
        await AuditarIngresoAsync("GOOGLE", usuario.UsuarioId, usuario.Email ?? email, ip, null);

        return new LoginResponseDto
        {
            Success = true,
            Token = preToken,
            TokenExpiration = preTokenExpiration,
            Email = usuario.Email ?? email
        };
    }

    /// <summary>
    /// Deja en la auditoría de seguridad cada ingreso a la aplicación, bueno o fallido, con el correo
    /// (o lo que se escribió en el login), la IP y el motivo del rechazo: AUTH.LOGIN.OK, AUTH.GOOGLE.FALLIDO…
    /// Lo leen la pestaña Auditoría de Accesos y el monitor de seguridad. Si falla, el ingreso sigue igual.
    /// </summary>
    private async Task AuditarIngresoAsync(string via, int? usuarioId, string? identificador, string? ip, string? motivo)
    {
        try
        {
            var detalle = JsonSerializer.Serialize(new
            {
                email = Recortar(identificador, 120),
                ip = Recortar(ip, 64),
                motivo,
            }, JsonAuditoria);
            await _auditoria.RegistrarAsync(
                usuarioId,
                $"AUTH.{via}.{(motivo is null ? "OK" : "FALLIDO")}",
                "Usuario",
                usuarioId?.ToString(),
                detalle);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo registrar el ingreso en la auditoria");
        }
    }

    private static string? Recortar(string? texto, int largo)
    {
        var limpio = texto?.Trim();
        if (string.IsNullOrEmpty(limpio)) return null;
        return limpio.Length <= largo ? limpio : limpio[..largo];
    }

    /// <summary>
    /// Solo entra quien está «Activo». Desactivar o eliminar a alguien en Accesos tiene que cortar el ingreso con
    /// clave y con Google, la elección de galería (que también renueva la sesión) y el perfil: antes ninguno miraba
    /// el estado y una cuenta dada de baja seguía entrando (QA 123, F-01).
    /// </summary>
    private static bool EstaActivo(Usuario usuario)
        => string.Equals(usuario.Estado?.Trim(), "Activo", StringComparison.OrdinalIgnoreCase);

    private static string MotivoNoActivo(Usuario usuario)
        => $"usuario {(string.IsNullOrWhiteSpace(usuario.Estado) ? "sin estado" : usuario.Estado.Trim().ToLowerInvariant())}";

    public async Task<LoginResponseDto> SelectEmpresaAsync(SelectEmpresaRequestDto request)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(request.UsuarioId);
            if (usuario is null || !EstaActivo(usuario))
            {
                return new LoginResponseDto { Success = false };
            }

            var empresas = await _empresaRepository.ListarPorUsuarioAsync(usuario.UsuarioId);

            return new LoginResponseDto
            {
                Success = true,
                Email = usuario.Email,
                ImagenPerfil = usuario.ImagenPerfil,
                EmpresasDisponibles = empresas.Select(MapEmpresa).ToList()
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error durante seleccion de empresa");
            return new LoginResponseDto { Success = false };
        }
    }

    public async Task<LoginResponseDto> ConfirmarEmpresaAsync(ConfirmarEmpresaRequestDto request)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(request.UsuarioId);
            if (usuario is null)
            {
                return new LoginResponseDto { Success = false };
            }

            // Confirmar la galería también entrega un token nuevo de 12 h: sin esto, quien tuviera un token
            // vigente seguía renovándolo después de que lo dieran de baja.
            if (!EstaActivo(usuario))
            {
                _logger.LogWarning("Confirmar galeria de un usuario no activo - {UsuarioId} ({Estado})", usuario.UsuarioId, usuario.Estado);
                await AuditarIngresoAsync("GALERIA", usuario.UsuarioId, usuario.Email, null, MotivoNoActivo(usuario));
                return new LoginResponseDto { Success = false };
            }

            var tieneAcceso = await _empresaRepository.UsuarioTieneAccesoAsync(request.UsuarioId, request.EmpresaId);
            if (!tieneAcceso)
            {
                return new LoginResponseDto { Success = false };
            }

            var empresa = await _empresaRepository.ObtenerPorIdAsync(request.EmpresaId);
            if (empresa is null)
            {
                return new LoginResponseDto { Success = false };
            }

            var roles = await _rolRepository.ListarPorUsuarioAsync(usuario.UsuarioId);
            var rolesNombres = roles.Select(x => x.Name).ToList();

            // Solo lectura si TODOS sus roles lo son: basta un rol que escriba para
            // que pueda escribir. Al SuperAdmin nunca se le aplica.
            var soloLectura = await _rolRepository.EsSoloLecturaAsync(usuario.UsuarioId);

            // Los modulos del usuario viajan en el token para no consultarlos en cada
            // peticion. Un cambio en la matriz se aplica cuando vuelve a iniciar sesion.
            var modulos = await _moduloRepository.ListarPorUsuarioAsync(usuario.UsuarioId);
            var moduloIds = modulos.Select(x => x.ModuloId).Distinct().ToList();

            var (token, expiration) = _tokenGenerator.GenerateToken(
                usuario,
                rolesNombres,
                empresa.EmpresaId,
                empresa.NombreComercial ?? empresa.RazonSocial,
                soloLectura,
                moduloIds);

            return new LoginResponseDto
            {
                Success = true,
                Token = token,
                TokenExpiration = expiration,
                Email = usuario.Email,
                ImagenPerfil = usuario.ImagenPerfil
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error durante confirmacion de empresa");
            return new LoginResponseDto { Success = false };
        }
    }

    public async Task<ApiResponse<UsuarioDto>> GetUserProfileAsync(int usuarioId, int? empresaIdSeleccionada = null)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(usuarioId);
            if (usuario is null)
            {
                return ApiResponse<UsuarioDto>.ErrorResponse("Usuario no encontrado");
            }

            // El perfil se pide al abrir la aplicación: si lo dieron de baja, la sesión que tenga abierta se corta
            // ahí, sin esperar a que venza el token.
            if (!EstaActivo(usuario))
            {
                return ApiResponse<UsuarioDto>.ErrorResponse("Su usuario no está activo. Pida a la administración que lo revise.");
            }

            var roles = await _rolRepository.ListarPorUsuarioAsync(usuarioId);
            var modulos = await _moduloRepository.ListarPorUsuarioAsync(usuarioId);
            var menuItems = ConstruirMenuJerarquico(modulos);

            Empresa? empresa = null;
            var empresaContextoId = empresaIdSeleccionada ?? usuario.EmpresaId;

            if (empresaIdSeleccionada.HasValue)
            {
                var tieneAcceso = await _empresaRepository.UsuarioTieneAccesoAsync(usuarioId, empresaIdSeleccionada.Value);
                if (!tieneAcceso)
                {
                    return ApiResponse<UsuarioDto>.ErrorResponse("Usuario sin acceso a la empresa seleccionada");
                }
            }

            if (empresaContextoId.HasValue)
            {
                empresa = await _empresaRepository.ObtenerPorIdAsync(empresaContextoId.Value);
            }

            var usuarioDto = MapUsuario(usuario, roles, empresa);
            usuarioDto.Menu = menuItems;

            return ApiResponse<UsuarioDto>.SuccessResponse(usuarioDto);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error obteniendo perfil");
            return ApiResponse<UsuarioDto>.ErrorResponse("Error obteniendo perfil", [ErrorInesperado]);
        }
    }

    private static List<ModuloMenuDto> ConstruirMenuJerarquico(List<Modulo> modulos)
    {
        List<ModuloMenuDto> Build(int? parentId)
        {
            return modulos
                .Where(x => x.ParentModuloId == parentId)
                .OrderBy(x => x.Orden ?? 0)
                .Select(x => new ModuloMenuDto
                {
                    ModuloId = x.ModuloId,
                    Nombre = x.Nombre,
                    Url = x.Url,
                    Icono = x.Icono,
                    Orden = x.Orden ?? 0,
                    IsClickable = x.IsClickable,
                    SubModulos = Build(x.ModuloId)
                })
                .ToList();
        }

        return Build(null);
    }

    private static EmpresaDto MapEmpresa(Empresa empresa)
    {
        return new EmpresaDto
        {
            EmpresaId = empresa.EmpresaId,
            RazonSocial = empresa.RazonSocial,
            NombreComercial = empresa.NombreComercial,
            Ruc = empresa.Ruc,
            Direccion = empresa.Direccion,
            Telefono = empresa.Telefono,
            Email = empresa.Email,
            Logo = empresa.Logo
        };
    }

    /// <summary>
    /// El usuario se cambia su propia clave. Hace falta la actual: sin esto, quien
    /// dejara una sesion abierta podria cambiarla y quedarse con la cuenta.
    /// </summary>
    public async Task<ApiResponse<string>> CambiarPasswordAsync(int usuarioId, CambiarPasswordRequestDto request)
    {
        try
        {
            var credenciales = await _usuarioRepository.ObtenerCredencialesAsync(usuarioId);
            if (credenciales is null)
            {
                return ApiResponse<string>.ErrorResponse("Usuario no encontrado");
            }

            var actualValida = _passwordHasher.VerifyPassword(
                request.PasswordActual, credenciales.Value.Hash, credenciales.Value.Salt, credenciales.Value.Iteraciones);
            if (!actualValida)
            {
                _logger.LogWarning("Cambio de contrasena rechazado: clave actual incorrecta ({UsuarioId})", usuarioId);
                return ApiResponse<string>.ErrorResponse("La contraseña actual no es correcta");
            }

            if (request.PasswordNueva.Trim().Length < 8)
            {
                return ApiResponse<string>.ErrorResponse("La nueva contraseña debe tener al menos 8 caracteres");
            }

            // La misma clave no es un cambio: se aceptaba y quien la conocía seguía entrando (F-10).
            if (_passwordHasher.VerifyPassword(
                    request.PasswordNueva.Trim(), credenciales.Value.Hash, credenciales.Value.Salt, credenciales.Value.Iteraciones))
            {
                return ApiResponse<string>.ErrorResponse("La nueva contraseña tiene que ser distinta de la actual");
            }

            var (hash, salt, algoritmo, iteraciones) = _passwordHasher.HashPassword(request.PasswordNueva.Trim());
            var ok = await _usuarioRepository.ActualizarPasswordAsync(usuarioId, hash, salt, algoritmo, iteraciones);

            return ok
                ? ApiResponse<string>.SuccessResponse("OK", "Contraseña actualizada correctamente")
                : ApiResponse<string>.ErrorResponse("No se pudo actualizar la contraseña");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error cambiando la contrasena del usuario {UsuarioId}", usuarioId);
            return ApiResponse<string>.ErrorResponse("Error cambiando la contraseña", [ErrorInesperado]);
        }
    }

    private static UsuarioDto MapUsuario(Usuario usuario, List<Rol> roles, Empresa? empresa)
    {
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
            IsSuperAdmin = usuario.IsSuperAdmin,
            IsProtectedSystemUser = usuario.IsProtectedSystemUser,
            FechaCreacion = usuario.FechaCreacion,
            Roles = roles.Select(x => x.Name).ToList(),
            Empresa = empresa is null ? null : MapEmpresa(empresa)
        };
    }
}
