using GaleriaApi.Application;
using GaleriaApi.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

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

app.Run();
