using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GaleriaApi.Application.Services;

public sealed class SaludSistemaService : ISaludSistemaService
{
    private readonly ISaludSistemaRepository _repo;
    private readonly IConfiguration _config;
    private readonly IHostEnvironment _env;

    public SaludSistemaService(ISaludSistemaRepository repo, IConfiguration config, IHostEnvironment env)
    {
        _repo   = repo;
        _config = config;
        _env    = env;
    }

    public async Task<SaludSistemaDto> ObtenerAsync(CancellationToken ct = default)
    {
        var sqlTask = _repo.ObtenerDiscoSqlServerAsync(ct);

        var servidor = GetDiscoServidor();
        var uploads  = GetDiscoUploads();
        var sql      = await sqlTask;

        return new SaludSistemaDto
        {
            DiscoServidor  = servidor,
            DiscoUploads   = uploads,
            DiscoBaseDatos = sql,
            ConsultadoEn   = DateTime.UtcNow,
            Entorno        = _env.EnvironmentName,
        };
    }

    private static DiskMetricDto GetDiscoServidor()
    {
        try
        {
            var drive = DriveInfo.GetDrives().FirstOrDefault(d => d.IsReady);
            if (drive == null)
                return new DiskMetricDto { Disponible = false, MensajeError = "No se encontró disco disponible." };

            double totalGB = drive.TotalSize / 1_073_741_824.0;
            double libreGB = drive.AvailableFreeSpace / 1_073_741_824.0;
            double usadoGB = totalGB - libreGB;
            double pct     = totalGB > 0 ? usadoGB / totalGB * 100.0 : 0;

            return new DiskMetricDto
            {
                TotalGB       = Math.Round(totalGB, 2),
                UsadoGB       = Math.Round(usadoGB, 2),
                LibreGB       = Math.Round(libreGB, 2),
                PorcentajeUso = Math.Round(pct,     1),
                Estado        = GetEstado(pct),
            };
        }
        catch (Exception ex)
        {
            return new DiskMetricDto { Disponible = false, MensajeError = ex.Message };
        }
    }

    private DiskMetricDto GetDiscoUploads()
    {
        try
        {
            var basePath     = _config["UploadSettings:BasePath"] ?? "uploads";
            var uploadsPath  = Path.IsPathRooted(basePath)
                ? basePath
                : Path.Combine(AppContext.BaseDirectory, basePath);

            if (!Directory.Exists(uploadsPath))
                return new DiskMetricDto
                {
                    TotalGB = 0, UsadoGB = 0, LibreGB = 0,
                    PorcentajeUso = 0, Estado = "ok", Archivos = 0,
                };

            var files        = Directory.GetFiles(uploadsPath, "*", SearchOption.AllDirectories);
            double totalBytes = files.Sum(f => new FileInfo(f).Length);
            double usadoGB   = totalBytes / 1_073_741_824.0;

            // Partición donde vive el directorio de uploads
            var drive = DriveInfo.GetDrives()
                .Where(d => d.IsReady)
                .OrderByDescending(d => d.Name.Length)
                .FirstOrDefault(d => uploadsPath.StartsWith(d.Name, StringComparison.OrdinalIgnoreCase))
                ?? DriveInfo.GetDrives().FirstOrDefault(d => d.IsReady);

            double totalGB  = drive != null ? drive.TotalSize             / 1_073_741_824.0 : 0;
            double libreGB  = drive != null ? drive.AvailableFreeSpace    / 1_073_741_824.0 : 0;
            double pct      = totalGB > 0   ? (totalGB - libreGB) / totalGB * 100.0         : 0;

            return new DiskMetricDto
            {
                TotalGB       = Math.Round(totalGB, 2),
                UsadoGB       = Math.Round(usadoGB, 3),
                LibreGB       = Math.Round(libreGB, 2),
                PorcentajeUso = Math.Round(pct,     1),
                Estado        = GetEstado(pct),
                Archivos      = files.Length,
            };
        }
        catch (Exception ex)
        {
            return new DiskMetricDto { Disponible = false, MensajeError = ex.Message };
        }
    }

    private static string GetEstado(double pct) =>
        pct >= 95 ? "critico" : pct >= 85 ? "advertencia" : "ok";
}
