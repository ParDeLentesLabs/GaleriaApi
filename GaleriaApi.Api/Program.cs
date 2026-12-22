using System.Text;
using GaleriaApi.Application;
using GaleriaApi.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(serverOptions =>
{
    var maxMB = builder.Configuration.GetValue<int>("UploadSettings:MaxRequestBodyMB", 50);
    serverOptions.Limits.MaxRequestBodySize = maxMB * 1024L * 1024L;
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<GaleriaApi.Api.Filters.EstadoUsuarioCache>();

builder.Services.AddControllers(options =>
{
    // Una cuenta dada de baja deja de operar aunque su token siga vigente (va primero: responde 401).
    options.Filters.Add<GaleriaApi.Api.Filters.EstadoUsuarioFilter>();

    // Y un token de acceso solo sirve mientras su sesión del servidor siga vigente: no cerrada, dentro de su límite de
    // duración y con uso en los últimos 30 minutos (S-11 y F-02).
    options.Filters.Add<GaleriaApi.Api.Filters.SesionActivaFilter>();

    // Una pestaña que muestra otra galería que la del token no lee ni graba nada: 409 GALERIA_CAMBIADA (S-31).
    options.Filters.Add<GaleriaApi.Api.Filters.GaleriaDeLaPestanaFilter>();

    // La matriz de modulos manda tambien en la API, no solo en el menu.
    options.Filters.Add<GaleriaApi.Api.Filters.ModuloAutorizacionFilter>();

    // Los roles de consulta no escriben: se rechaza en la API, no solo en la interfaz.
    options.Filters.Add<GaleriaApi.Api.Filters.SoloLecturaFilter>();
})
// Datos que no se pueden leer o que no caben: un 400 con «message» en español en vez del texto técnico en inglés (I-02).
.ConfigureApiBehaviorOptions(options =>
    options.InvalidModelStateResponseFactory = GaleriaApi.Api.Errores.ErroresDeModelo.Respuesta);
builder.Services.AddOpenApi();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
// Snapshot diario del tamaño de la base para el panel Estado del Sistema
builder.Services.AddSingleton<GaleriaApi.Infrastructure.Repositories.Auth.RolesSeeder>();
builder.Services.AddSingleton<GaleriaApi.Infrastructure.Repositories.EsquemaSeeder>();
builder.Services.AddHostedService<GaleriaApi.Api.BackgroundServices.MetricasBaseDatosHostedService>();
builder.Services.AddHostedService<GaleriaApi.Api.BackgroundServices.TipoCambioHostedService>();
// Los contratos firmados por adelantado (FUTURO) pasan a ACTUAL el día en que empiezan.
builder.Services.AddHostedService<GaleriaApi.Api.BackgroundServices.ContratosFuturosHostedService>();
// Cierre automático de caja a las 00:00 de Lima (revisión funcional del 07/12/2026).
builder.Services.AddHostedService<GaleriaApi.Api.BackgroundServices.CierreCajaHostedService>();

const string CorsPolicyName = "FrontendCors";
var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? ["http://localhost:5173"];

builder.Services.AddCors(options =>
{
    options.AddPolicy(CorsPolicyName, policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

var jwtSettings = builder.Configuration.GetSection("JwtSettings");
var jwtSecret = jwtSettings["SecretKey"] ?? throw new InvalidOperationException("JWT SecretKey no configurado");
var jwtKey = Encoding.UTF8.GetBytes(jwtSecret);

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = false;
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(jwtKey),
        ValidateIssuer = true,
        ValidIssuer = jwtSettings["Issuer"],
        ValidateAudience = true,
        ValidAudience = jwtSettings["Audience"],
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero
    };
});

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("PreAuthToken", policy =>
        policy.RequireAuthenticatedUser().RequireClaim("token_type", "pre_auth"));

    options.AddPolicy("AccessToken", policy =>
        policy.RequireAuthenticatedUser().RequireClaim("token_type", "access"));

    // Gestion de accesos: solo el administrador supremo ve y configura usuarios,
    // roles, galerias y auditoria. Antes bastaba con estar logueado, asi que
    // cualquier usuario podia listar a todos y hasta asignarse SuperAdmin.
    options.AddPolicy("GestionAccesos", policy =>
        policy.RequireAuthenticatedUser()
              .RequireClaim("token_type", "access")
              .RequireAssertion(ctx =>
                  ctx.User.HasClaim("is_superadmin", "true") ||
                  ctx.User.IsInRole("SuperAdmin")));

    // Gestión de usuarios: el SuperAdmin y los administradores de galería (AdminGaleria). El alcance de cada uno (a quiénes
    // puede cambiar) lo decide AccesosService; lo que sigue siendo solo del SuperAdmin está en GestionAccesos.
    options.AddPolicy("GestionUsuarios", policy =>
        policy.RequireAuthenticatedUser()
              .RequireClaim("token_type", "access")
              .RequireAssertion(ctx =>
                  ctx.User.HasClaim("is_superadmin", "true") ||
                  ctx.User.IsInRole("SuperAdmin") ||
                  ctx.User.IsInRole("AdminGaleria")));

    options.AddPolicy("PreAuthOrAccessToken", policy =>
        policy.RequireAuthenticatedUser().RequireAssertion(ctx =>
            ctx.User.HasClaim("token_type", "pre_auth") || ctx.User.HasClaim("token_type", "access")));
});

// Tope de ingresos por IP: además del bloqueo por cuenta (5 fallos → 5 minutos), una misma IP no puede probar claves de
// muchas cuentas a toda velocidad (S-09). Seguridad:IngresosPorMinuto lo cambia (30 por defecto).
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (contexto, cancelacion) =>
    {
        contexto.HttpContext.Response.ContentType = "application/json";
        await contexto.HttpContext.Response.WriteAsJsonAsync(new
        {
            message = "Demasiados intentos de ingreso desde este equipo. Espere un minuto e inténtelo de nuevo.",
            codigo = "DEMASIADOS_INTENTOS",
        }, cancelacion);
    };
    var porMinuto = int.TryParse(builder.Configuration["Seguridad:IngresosPorMinuto"], out var valor) && valor > 0 ? valor : 30;
    options.AddPolicy("ingreso", contexto => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        contexto.Connection.RemoteIpAddress?.ToString() ?? "sin-ip",
        _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
        {
            PermitLimit = porMinuto,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        }));
});

// nginx, en el mismo servidor, manda la IP real del cliente en X-Forwarded-For. Solo se le cree a lo
// que llega por la red interna de Docker o por loopback: desde internet la API ya no es alcanzable
// (firewall de Galería), así que nadie de afuera puede inventarse la cabecera.
builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
                             | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("172.16.0.0/12"));
    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("10.0.0.0/8"));
    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("192.168.0.0/16"));
});

var app = builder.Build();

app.UseForwardedHeaders();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var feature = context.Features.Get<IExceptionHandlerFeature>();
        if (feature is null) return;

        var ex = feature.Error;
        var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();

        // Codigo corto que ve el usuario y que permite ubicar el error en el log.
        var referencia = context.TraceIdentifier;

        // S-32: otra persona cambió la ficha mientras se editaba. No es una falla: 409 con su código para que la pantalla recargue.
        if (ex is GaleriaApi.Domain.Services.FichaCambiadaException cambiada)
        {
            logger.LogInformation("[FICHA_CAMBIADA] {Method} {Path}", context.Request.Method, context.Request.Path);
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new { message = cambiada.Message, codigo = GaleriaApi.Domain.Services.FichaCambiadaException.Codigo });
            return;
        }

        // Las validaciones de los servicios lanzan ArgumentException con el motivo para el usuario: si un controlador no
        // la atrapa, es un 400 y no un 500 (B-07 del CODIGO 123). Las subclases (ArgumentNullException,
        // ArgumentOutOfRangeException) y las que lanzan .NET o las librerias (por ejemplo System.Xml) siguen siendo 500
        // con referencia: su texto es tecnico y en ingles (F-15).
        if (GaleriaApi.Api.Errores.ErrorDeDatos.EsValidacionDelSistema(ex))
        {
            // Con la excepción: si la validación salió de un lugar inesperado, la traza dice de dónde (M-14).
            logger.LogWarning(ex, "[VALIDACION] Ref {Referencia} | {Method} {Path} | {Message}",
                referencia, context.Request.Method, context.Request.Path, ex.Message);
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new { message = ex.Message, referencia });
            return;
        }

        // Un texto o un numero fuera de medida, una fecha fuera de rango o un repetido llegan como error de SQL: son
        // datos del pedido, no fallas del servidor (B-04 del CODIGO 123).
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is Microsoft.Data.SqlClient.SqlException sql
                && GaleriaApi.Api.Errores.ErrorDeDatos.Traducir(sql.Number, sql.Message) is { } datos)
            {
                logger.LogWarning(ex,
                    "[DATOS FUERA DE MEDIDA] Ref {Referencia} | {Method} {Path} | SQL {Numero} -> {Estado}",
                    referencia, context.Request.Method, context.Request.Path, sql.Number, datos.Estado);
                context.Response.StatusCode = datos.Estado;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsJsonAsync(new { message = datos.Mensaje, referencia });
                return;
            }
        }

        logger.LogError(ex,
            "[EXCEPCION NO MANEJADA] Ref {Referencia} | {Method} {Path}{QueryString} | Tipo: {ExceptionType} | Mensaje: {Message}",
            referencia,
            context.Request.Method,
            context.Request.Path,
            context.Request.QueryString,
            ex.GetType().FullName,
            ex.Message);

        context.Response.StatusCode = 500;
        context.Response.ContentType = "application/json";

        object body;
        if (app.Environment.IsDevelopment())
        {
            body = new
            {
                error = "Error interno del servidor",
                type = ex.GetType().FullName,
                message = ex.Message,
                innerException = ex.InnerException?.Message,
                stackTrace = ex.StackTrace,
                referencia
            };
        }
        else
        {
            body = new
            {
                error = "Error interno del servidor",
                message = $"Ocurrió un error inesperado. Código de referencia: {referencia}",
                referencia
            };
        }

        await context.Response.WriteAsJsonAsync(body);
    });
});

app.UseCors(CorsPolicyName);
app.UseRateLimiter();
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", (IHostEnvironment env) =>
    Results.Ok(new
    {
        status = "ok",
        message = "Galeria API funcionando correctamente",
        service = "GaleriaApi",
        environment = env.EnvironmentName,
        serverTimeUtc = DateTime.UtcNow
    }));

app.MapControllers();

// Deja listos los roles operativos y su reparto de modulos antes de atender peticiones.
using (var scope = app.Services.CreateScope())
{
    var sembrador = scope.ServiceProvider.GetRequiredService<GaleriaApi.Infrastructure.Repositories.Auth.RolesSeeder>();
    await sembrador.SembrarAsync();

    // Y el esquema de las migraciones que se aplican solas (027 tablas, 028 columnas).
    var esquema = scope.ServiceProvider.GetRequiredService<GaleriaApi.Infrastructure.Repositories.EsquemaSeeder>();
    await esquema.AsegurarAsync();
}

app.Run();
