using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GaleriaApi.Application.Services;

public sealed class SaludSistemaService : ISaludSistemaService
{
    private const int DiasHistorial = 90;

    private readonly ISaludSistemaRepository _repo;
    private readonly IConfiguration _config;
    private readonly IHostEnvironment _env;

    public SaludSistemaService(ISaludSistemaRepository repo, IConfiguration config, IHostEnvironment env)
    {
        _repo   = repo;
        _config = config;
        _env    = env;
    }

    public async Task<SaludSistemaDto> ObtenerAsync(int empresaId, CancellationToken ct = default)
    {
        var sqlDiscoTask    = _repo.ObtenerDiscoSqlServerAsync(ct);
        var sqlMetricasTask = _repo.ObtenerMetricasSqlServerAsync(ct);

        var servidor    = GetDiscoServidor();
        var uploads     = GetDiscoUploads();
        var sqlDisco    = await sqlDiscoTask;
        var sqlMetricas = await sqlMetricasTask;

        // Snapshot diario de tamaño (idempotente por día). Si falla (sin permiso/tabla) no rompe la consulta.
        try { await _repo.RegistrarSnapshotCrecimientoAsync(ct); }
        catch { /* se informa en Recomendaciones si no hay historial */ }

        var crecimiento = await _repo.ObtenerCrecimientoAsync(DiasHistorial, ct);

        // La revision de catalogos no debe tumbar el panel si una tabla no existe todavia.
        IReadOnlyList<RevisionConfiguracionDto> configuracion;
        try { configuracion = await _repo.ObtenerRevisionConfiguracionAsync(empresaId, ct); }
        catch { configuracion = Array.Empty<RevisionConfiguracionDto>(); }

        return new SaludSistemaDto
        {
            DiscoServidor  = servidor,
            DiscoUploads   = uploads,
            DiscoBaseDatos = sqlDisco,
            SqlServer      = Enriquecer(sqlMetricas, crecimiento, sqlDisco),
            ConsultadoEn   = DateTime.UtcNow,
            Entorno        = _env.EnvironmentName,
            Configuracion  = configuracion,
        };
    }

    // ── Recomendaciones y estados ──────────────────────────────────────────────

    /// <summary>
    /// 'max server memory' sugerido: 256 MB para el motor + 2 × datos usados (para que la base
    /// completa quepa en caché con margen), mínimo 512 MB y tope 60 % de la RAM que ve SQL Server
    /// (el resto queda para el sistema y los demás contenedores del VPS). Redondeado a 128 MB.
    /// </summary>
    internal static (double RecomendadoMB, string Criterio) CalcularRecomendacion(double datosUsadosMB, double ramVistaMB)
    {
        const double minimo = 512;
        var calculado = 256 + 2 * datosUsadosMB;
        var tope      = Math.Max(minimo, ramVistaMB * 0.6);
        var rec       = Math.Clamp(calculado, minimo, tope);
        rec = Math.Ceiling(rec / 128) * 128;
        return (rec, "256 MB para el motor + 2 × datos usados; mínimo 512 MB; tope 60 % de la RAM que ve SQL Server");
    }

    private static SqlServerMetricasDto Enriquecer(
        SqlServerMetricasDto m,
        IReadOnlyList<CrecimientoPuntoDto> crecimiento,
        DiskMetricDto disco)
    {
        if (!m.Disponible)
            return m with { Crecimiento = crecimiento };

        var recomendaciones = new List<string>();

        // Memoria
        var app         = m.BasesDatos.FirstOrDefault(b => b.EsAplicacion);
        var datosUsados = app?.DatosUsadosMB ?? app?.DatosMB ?? 0;
        var (recMB, criterio) = CalcularRecomendacion(datosUsados, m.Memoria.RamVistaMB);
        var estadoMem = "ok";

        if (m.Memoria.MaxServerMemoryMB is null)
        {
            estadoMem = "advertencia";
            recomendaciones.Add(
                $"'max server memory' sin límite: SQL Server puede crecer hasta ~{m.Memoria.RamVistaMB:N0} MB y dejar sin RAM al resto del servidor. " +
                $"Fijarlo en {recMB:N0} MB (sp_configure 'max server memory (MB)', {recMB:N0}).");
        }
        else if (m.Memoria.MaxServerMemoryMB < 512)
        {
            estadoMem = "advertencia";
            recomendaciones.Add($"'max server memory' es {m.Memoria.MaxServerMemoryMB:N0} MB (< 512): el motor puede quedarse corto incluso con bases pequeñas.");
        }
        else if (m.Memoria.MaxServerMemoryMB > recMB * 1.5)
        {
            recomendaciones.Add($"'max server memory' ({m.Memoria.MaxServerMemoryMB:N0} MB) está muy por encima de lo que necesita la base hoy ({recMB:N0} MB); es RAM que no queda para el resto del servidor.");
        }

        if (m.Memoria.PageLifeExpectancySeg > 0 && m.Memoria.PageLifeExpectancySeg < 300)
        {
            estadoMem = "critico";
            recomendaciones.Add($"Page life expectancy de {m.Memoria.PageLifeExpectancySeg} s (< 300): las páginas se expulsan de la caché muy rápido, falta memoria para el buffer pool.");
        }

        if (m.Memoria.RamVistaMB > 0 && m.Memoria.RamDisponibleMB / m.Memoria.RamVistaMB < 0.15)
        {
            if (estadoMem == "ok") estadoMem = "advertencia";
            recomendaciones.Add($"Solo {m.Memoria.RamDisponibleMB:N0} MB de RAM disponible en el servidor (< 15 % de {m.Memoria.RamVistaMB:N0} MB).");
        }

        // Bases de datos: log desproporcionado (recovery FULL sin backups) o casi lleno
        var bases = m.BasesDatos.Select(b =>
        {
            var datosRef = Math.Max(b.DatosUsadosMB ?? b.DatosMB, 1);
            var estado   = "ok";
            string? obs  = null;

            // Solo si el log además está lleno (≥ 50 %) o no se sabe: un log grande y casi vacío solo es
            // espacio reservado (p. ej. heredado de un respaldo) y los backups de log lo vacían bien.
            if (b.Recovery == "FULL" && b.LogMB > 512 && b.LogMB > 5 * datosRef
                && (b.LogUsadoPct is null || b.LogUsadoPct >= 50))
            {
                estado = "advertencia";
                obs    = "Recovery FULL sin backups de log: el log nunca se trunca y crece sin límite.";
                recomendaciones.Add(
                    $"{b.Nombre}: log de {b.LogMB:N0} MB frente a {datosRef:N0} MB de datos. Cambiar a recovery SIMPLE (dev/QA) " +
                    "o programar backups de log; después reducir el archivo con DBCC SHRINKFILE.");
            }
            else if (b.LogUsadoPct >= 90 && b.LogMB >= 256)
            {
                // Solo logs de tamaño relevante: uno de pocos MB al 96 % (msdb, model) simplemente autocrece.
                estado = "advertencia";
                obs    = "Log casi lleno.";
            }

            return b with { Estado = estado, Observacion = obs };
        }).ToList();

        // Proyección de crecimiento con el historial de la base de la aplicación
        double? mbPorMes = null;
        var serie = crecimiento
            .Where(p => p.BaseDatos == m.BaseAplicacion && p.DatosUsadosMB.HasValue)
            .OrderBy(p => p.FechaUtc)
            .ToList();

        if (serie.Count >= 2 && (serie[^1].FechaUtc - serie[0].FechaUtc).TotalDays >= 1)
        {
            var dias  = (serie[^1].FechaUtc - serie[0].FechaUtc).TotalDays;
            var delta = serie[^1].DatosUsadosMB!.Value - serie[0].DatosUsadosMB!.Value;
            mbPorMes  = Math.Round(delta / dias * 30, 1);

            if (mbPorMes > 0 && disco.Disponible && disco.LibreGB > 0)
            {
                var anios = disco.LibreGB * 1024 / mbPorMes.Value / 12;
                recomendaciones.Add($"Crecimiento observado: {mbPorMes:N1} MB/mes. Con {disco.LibreGB:N1} GB libres el disco alcanza para ~{anios:N1} años a este ritmo.");
            }
            else if (mbPorMes <= 0)
            {
                recomendaciones.Add("La base no ha crecido en el período observado.");
            }
        }
        else
        {
            recomendaciones.Add("El historial de tamaño se registra una vez al día; con 2 o más días de datos aparecerá la proyección de crecimiento.");
        }

        return m with
        {
            Memoria = m.Memoria with
            {
                RecomendadoMB         = recMB,
                CriterioRecomendacion = criterio,
                Estado                = estadoMem,
            },
            BasesDatos         = bases,
            Crecimiento        = crecimiento,
            CrecimientoMBPorMes = mbPorMes,
            Recomendaciones    = recomendaciones,
        };
    }

    // ── Discos ────────────────────────────────────────────────────────────────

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
