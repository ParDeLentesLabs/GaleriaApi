using System.Text.Encodings.Web;
using System.Text.Json;
using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Interfaces.Auth;
using GaleriaApi.Application.Interfaces.Security;
using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Domain.Services;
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
    private readonly IBloqueoIngresoRepository _bloqueos;
    private readonly IAvisoSeguridadRepository _avisos;
    private readonly ISesionService _sesiones;
    private readonly TimeProvider _reloj;
    private readonly ILogger<AuthService> _logger;
    private readonly string? _googleClientId;
    private readonly int _minutosDeSesion;

    // Para que quien escribe un usuario que no existe tarde lo mismo que quien se equivoca de clave (S-22). Se calcula una
    // sola vez para todo el servidor: así cada intento gasta una sola verificación, como una clave equivocada.
    private static (byte[] Hash, byte[] Salt, int Iteraciones)? _claveFalsa;
    private static readonly object CandadoClaveFalsa = new();

    public AuthService(
        IUsuarioRepository usuarioRepository,
        IRolRepository rolRepository,
        IModuloRepository moduloRepository,
        IEmpresaRepository empresaRepository,
        IPasswordHasher passwordHasher,
        IJwtTokenGenerator tokenGenerator,
        IAuditoriaSeguridadRepository auditoria,
        IBloqueoIngresoRepository bloqueos,
        IAvisoSeguridadRepository avisos,
        ISesionService sesiones,
        TimeProvider reloj,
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
        _bloqueos = bloqueos;
        _avisos = avisos;
        _sesiones = sesiones;
        _reloj = reloj;
        _logger = logger;
        _googleClientId = configuration["GoogleAuth:ClientId"];

        // El límite absoluto de una sesión es lo que dura el token de acceso (JwtSettings:ExpirationMinutes).
        _minutosDeSesion = int.TryParse(configuration["JwtSettings:ExpirationMinutes"], out var minutos) && minutos > 0 ? minutos : 60;
    }

    public async Task<LoginResponseDto> LoginAsync(LoginRequestDto request, string? ip = null)
    {
        try
        {
            var ahora = _reloj.GetUtcNow();
            var emailNormalizado = request.EmailOrUsername.ToUpperInvariant();
            var usuario = await _usuarioRepository.ObtenerPorEmailONombreUsuarioAsync(emailNormalizado, request.EmailOrUsername);

            if (usuario is null)
            {
                // La misma demora que una clave equivocada: no se distingue «no existe» por el tiempo de respuesta.
                GastarTiempoDeVerificacion(request.Password);
                _logger.LogWarning("Intento de login fallido: usuario no encontrado - {EmailOrUsername}", request.EmailOrUsername);
                await AuditarIngresoAsync("LOGIN", null, request.EmailOrUsername, ip, "usuario inexistente");
                return new LoginResponseDto { Success = false };
            }

            // Una cuenta bloqueada por intentos fallidos no prueba claves: ni siquiera la correcta entra (S-09).
            var guardado = await _bloqueos.ObtenerAsync(usuario.UsuarioId);
            var bloqueo = guardado?.Estado ?? EstadoBloqueo.Limpio;
            if (bloqueo.CuentaBloqueada)
            {
                await AuditarIngresoAsync("LOGIN", usuario.UsuarioId, usuario.Email, ip, "cuenta bloqueada por intentos fallidos");
                return Rechazo(ReglasBloqueoIngreso.MensajeCuentaBloqueada, "CUENTA_BLOQUEADA");
            }

            if (ReglasBloqueoIngreso.EstaBloqueadaPorTiempo(bloqueo, ahora))
            {
                await AuditarIngresoAsync("LOGIN", usuario.UsuarioId, usuario.Email, ip, "bloqueada unos minutos por intentos fallidos");
                return Rechazo(ReglasBloqueoIngreso.MensajeBloqueoTemporal(bloqueo, ahora), "BLOQUEO_TEMPORAL");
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
                return await RegistrarFalloDeClaveAsync(usuario, ip);
            }

            // Se mira después de la clave: así la respuesta no dice qué cuentas están dadas de baja.
            if (!EstaActivo(usuario))
            {
                _logger.LogWarning("Intento de login de un usuario no activo - {UsuarioId} ({Estado})", usuario.UsuarioId, usuario.Estado);
                await AuditarIngresoAsync("LOGIN", usuario.UsuarioId, usuario.Email, ip, MotivoNoActivo(usuario));
                return new LoginResponseDto { Success = false };
            }

            // Clave correcta: los fallos anteriores dejan de contar.
            if (bloqueo.HayAlgoQueReiniciar)
            {
                await _bloqueos.ReiniciarAsync(usuario.UsuarioId);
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

        // La cuenta bloqueada por intentos fallidos no entra por ningún camino hasta que un SuperAdmin la desbloquee. El bloqueo
        // de unos minutos es solo por adivinar claves: Google ya probó quién es.
        var bloqueo = (await _bloqueos.ObtenerAsync(usuario.UsuarioId))?.Estado ?? EstadoBloqueo.Limpio;
        if (bloqueo.CuentaBloqueada)
        {
            await AuditarIngresoAsync("GOOGLE", usuario.UsuarioId, usuario.Email ?? email, ip, "cuenta bloqueada por intentos fallidos");
            return Rechazo(ReglasBloqueoIngreso.MensajeCuentaBloqueada, "CUENTA_BLOQUEADA");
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

    private static LoginResponseDto Rechazo(string mensaje, string codigo)
        => new() { Success = false, Message = mensaje, Codigo = codigo };

    /// <summary>
    /// Anota una clave incorrecta en la cuenta y decide si la ronda terminó: 5 fallos seguidos bloquean 5 minutos; otros 5
    /// después bloquean la cuenta hasta que un SuperAdmin la desbloquee, y se le avisa (S-09). Se guarda con la versión de la
    /// fila para que dos intentos a la vez no se pisen.
    /// </summary>
    private async Task<LoginResponseDto> RegistrarFalloDeClaveAsync(Usuario usuario, string? ip)
    {
        EstadoBloqueo nuevo = EstadoBloqueo.Limpio;
        var resultado = ResultadoFallo.Fallo;

        for (var vuelta = 0; vuelta < 5; vuelta++)
        {
            var guardado = await _bloqueos.ObtenerAsync(usuario.UsuarioId);
            if (guardado is null) return new LoginResponseDto { Success = false };

            (nuevo, resultado) = ReglasBloqueoIngreso.RegistrarFallo(guardado.Estado, _reloj.GetUtcNow());
            if (await _bloqueos.GuardarAsync(usuario.UsuarioId, nuevo, guardado.Version)) break;
        }

        switch (resultado)
        {
            case ResultadoFallo.BloqueoTemporal:
                await AuditarAsync("AUTH.LOGIN.BLOQUEO_TEMPORAL", usuario.UsuarioId, new
                {
                    email = Recortar(usuario.Email, 120),
                    ip = Recortar(ip, 64),
                    minutos = ReglasBloqueoIngreso.MinutosDeBloqueo,
                });
                break;

            case ResultadoFallo.CuentaBloqueada:
                await AuditarAsync("AUTH.CUENTA.BLOQUEADA", usuario.UsuarioId, new
                {
                    email = Recortar(usuario.Email, 120),
                    ip = Recortar(ip, 64),
                    motivo = $"{ReglasBloqueoIngreso.MaximoIntentos} contraseñas incorrectas seguidas, por segunda vez",
                });
                await AvisarCuentaBloqueadaAsync(usuario, ip);
                // Sin sesiones abiertas: un token anterior tampoco sirve para una cuenta bloqueada.
                await _sesiones.CerrarDeUsuariosAsync([usuario.UsuarioId], MotivosCierreSesion.Bloqueo);
                break;
        }

        var mensaje = ReglasBloqueoIngreso.MensajeDeFallo(nuevo, resultado);
        return resultado switch
        {
            ResultadoFallo.BloqueoTemporal => Rechazo(mensaje!, "BLOQUEO_TEMPORAL"),
            ResultadoFallo.CuentaBloqueada => Rechazo(mensaje!, "CUENTA_BLOQUEADA"),
            _ => new LoginResponseDto { Success = false, Message = mensaje },
        };
    }

    private async Task AvisarCuentaBloqueadaAsync(Usuario usuario, string? ip)
    {
        try
        {
            await _avisos.CrearAsync(
                AvisoSeguridad.TipoCuentaBloqueada,
                usuario.UsuarioId,
                $"Cuenta bloqueada: {usuario.Email}",
                $"{ReglasBloqueoIngreso.MaximoIntentos} contraseñas incorrectas seguidas, por segunda vez" +
                (string.IsNullOrWhiteSpace(ip) ? "." : $" (desde la IP {Recortar(ip, 64)}).") +
                " Revise si fue la persona o un intento ajeno y, si corresponde, desbloquéela en Accesos.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo dejar el aviso de la cuenta bloqueada {UsuarioId}", usuario.UsuarioId);
        }
    }

    private void GastarTiempoDeVerificacion(string clave)
    {
        (byte[] Hash, byte[] Salt, int Iteraciones) falsa;
        lock (CandadoClaveFalsa)
        {
            _claveFalsa ??= CalcularClaveFalsa();
            falsa = _claveFalsa.Value;
        }

        _passwordHasher.VerifyPassword(clave ?? string.Empty, falsa.Hash, falsa.Salt, falsa.Iteraciones);
    }

    private (byte[] Hash, byte[] Salt, int Iteraciones) CalcularClaveFalsa()
    {
        var (hash, salt, _, iteraciones) = _passwordHasher.HashPassword(Guid.NewGuid().ToString("N"));
        return (hash, salt, iteraciones);
    }

    /// <summary>
    /// Deja en la auditoría de seguridad cada ingreso a la aplicación, bueno o fallido, con el correo
    /// (o lo que se escribió en el login), la IP y el motivo del rechazo: AUTH.LOGIN.OK, AUTH.GOOGLE.FALLIDO…
    /// Lo leen la pestaña Auditoría de Accesos y el monitor de seguridad. Si falla, el ingreso sigue igual.
    /// </summary>
    private async Task AuditarIngresoAsync(string via, int? usuarioId, string? identificador, string? ip, string? motivo)
    {
        await AuditarAsync(
            $"AUTH.{via}.{(motivo is null ? "OK" : "FALLIDO")}",
            usuarioId,
            new { email = Recortar(identificador, 120), ip = Recortar(ip, 64), motivo });
    }

    private async Task AuditarAsync(string accion, int? usuarioId, object detalle)
    {
        try
        {
            await _auditoria.RegistrarAsync(
                usuarioId,
                accion,
                "Usuario",
                usuarioId?.ToString(),
                JsonSerializer.Serialize(detalle, JsonAuditoria));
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

    public async Task<LoginResponseDto> ConfirmarEmpresaAsync(ConfirmarEmpresaRequestDto request, ContextoDeSesion contexto)
    {
        try
        {
            var usuario = await _usuarioRepository.ObtenerPorIdAsync(request.UsuarioId);
            if (usuario is null)
            {
                return new LoginResponseDto { Success = false };
            }

            // Confirmar la galería abre la sesión de trabajo: sin esto, quien tuviera un token vigente seguía renovándolo
            // después de que lo dieran de baja.
            if (!EstaActivo(usuario))
            {
                _logger.LogWarning("Confirmar galeria de un usuario no activo - {UsuarioId} ({Estado})", usuario.UsuarioId, usuario.Estado);
                await AuditarIngresoAsync("GALERIA", usuario.UsuarioId, usuario.Email, contexto.Ip, MotivoNoActivo(usuario));
                return new LoginResponseDto { Success = false };
            }

            var bloqueo = (await _bloqueos.ObtenerAsync(usuario.UsuarioId))?.Estado ?? EstadoBloqueo.Limpio;
            if (bloqueo.CuentaBloqueada)
            {
                await AuditarIngresoAsync("GALERIA", usuario.UsuarioId, usuario.Email, contexto.Ip, "cuenta bloqueada por intentos fallidos");
                return Rechazo(ReglasBloqueoIngreso.MensajeCuentaBloqueada, "CUENTA_BLOQUEADA");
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

            // S-30: el rol es de la persona en cada galería. El token lleva los roles, los módulos y la marca de solo
            // lectura de la galería elegida, no los de todas.
            var roles = await _rolRepository.ListarPorUsuarioEnGaleriaAsync(usuario.UsuarioId, empresa.EmpresaId);
            var rolesNombres = roles.Select(x => x.Name).ToList();
            if (rolesNombres.Count == 0)
            {
                await AuditarIngresoAsync("GALERIA", usuario.UsuarioId, usuario.Email, contexto.Ip, $"sin rol en la galería {empresa.EmpresaId}");
                return Rechazo(
                    "No tiene un rol en esta galería. Pida al administrador que se lo asigne o elija otra galería.",
                    "SIN_ROL_EN_GALERIA");
            }

            // Solo lectura si TODOS sus roles lo son: basta un rol que escriba para
            // que pueda escribir. Al SuperAdmin nunca se le aplica.
            var soloLectura = await _rolRepository.EsSoloLecturaEnGaleriaAsync(usuario.UsuarioId, empresa.EmpresaId);

            // Los modulos del usuario viajan en el token para no consultarlos en cada
            // peticion. Un cambio en la matriz cierra las sesiones de quienes lo tienen: vuelven a ingresar.
            var modulos = await _moduloRepository.ListarPorUsuarioEnGaleriaAsync(usuario.UsuarioId, empresa.EmpresaId);
            var moduloIds = modulos.Select(x => x.ModuloId).Distinct().ToList();

            // La sesión. Con el token de ingreso (pre_auth) nace una nueva con su límite de duración. Con un token de acceso
            // (cambiar de galería) se conserva la misma sesión y su mismo límite: elegir galería ya no renueva nada (F-02).
            SesionUsuario sesion;
            if (contexto.SesionActual is { } sesionActual)
            {
                var estado = await _sesiones.ValidarAsync(sesionActual, usuario.UsuarioId, cuentaActividad: true);
                if (!estado.Vigente || estado.Sesion is null)
                {
                    return Rechazo(estado.Mensaje ?? "La sesión terminó: vuelva a ingresar.", estado.Codigo ?? "SESION_INVALIDA");
                }

                sesion = estado.Sesion;
                await _sesiones.CambiarGaleriaAsync(sesion.SesionId, empresa.EmpresaId);
            }
            else
            {
                var vence = ReglasSesion.Vencimiento(
                    _reloj.GetUtcNow().UtcDateTime, TimeSpan.FromMinutes(_minutosDeSesion), _sesiones.HoraDeCierre);
                sesion = await _sesiones.CrearAsync(usuario.UsuarioId, empresa.EmpresaId, vence, contexto.Ip, contexto.Navegador);
                await RegistrarUltimoIngresoAsync(usuario.UsuarioId);
            }

            var (token, expiration) = _tokenGenerator.GenerateToken(
                usuario,
                rolesNombres,
                empresa.EmpresaId,
                empresa.NombreComercial ?? empresa.RazonSocial,
                soloLectura,
                moduloIds,
                sesion.SesionId,
                sesion.ExpiraEnUtc);

            return new LoginResponseDto
            {
                Success = true,
                Token = token,
                TokenExpiration = expiration,
                Email = usuario.Email,
                ImagenPerfil = usuario.ImagenPerfil,
                SesionExpiraEn = sesion.ExpiraEnUtc,
                InactividadMinutos = _sesiones.MinutosDeInactividadParaLaPantalla,
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error durante confirmacion de empresa");
            return new LoginResponseDto { Success = false };
        }
    }

    private async Task RegistrarUltimoIngresoAsync(int usuarioId)
    {
        try
        {
            await _bloqueos.RegistrarIngresoAsync(usuarioId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo anotar el último ingreso de {UsuarioId}", usuarioId);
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

            // S-30: los roles y el menú de la galería en la que está trabajando.
            var empresaDeLosRoles = empresaIdSeleccionada ?? usuario.EmpresaId;
            var roles = await _rolRepository.ListarPorUsuarioEnGaleriaAsync(usuarioId, empresaDeLosRoles);
            var modulos = await _moduloRepository.ListarPorUsuarioEnGaleriaAsync(usuarioId, empresaDeLosRoles);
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
            Logo = FotoGaleria.UrlPublica(empresa.EmpresaId, empresa.Logo)
        };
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
