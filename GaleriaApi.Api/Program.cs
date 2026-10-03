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

    // La matriz de modulos manda tambien en la API, no solo en el menu.
    options.Filters.Add<GaleriaApi.Api.Filters.ModuloAutorizacionFilter>();

    // Los roles de consulta no escriben: se rechaza en la API, no solo en la interfaz.
    options.Filters.Add<GaleriaApi.Api.Filters.SoloLecturaFilter>();
});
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

    options.AddPolicy("PreAuthOrAccessToken", policy =>
        policy.RequireAuthenticatedUser().RequireAssertion(ctx =>
            ctx.User.HasClaim("token_type", "pre_auth") || ctx.User.HasClaim("token_type", "access")));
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
