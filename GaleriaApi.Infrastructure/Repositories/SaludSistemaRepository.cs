using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class SaludSistemaRepository : BaseRepository, ISaludSistemaRepository
{
    public SaludSistemaRepository(IConfiguration configuration) : base(configuration) { }

    public async Task<DiskMetricDto> ObtenerDiscoSqlServerAsync(CancellationToken ct = default)
    {
        try
        {
            await using var conn = CreateConnection();
            await conn.OpenAsync(ct);

            const string sql = @"
                SELECT
                    total_bytes     / 1073741824.0 AS TotalGB,
                    available_bytes / 1073741824.0 AS AvailableGB,
                    (total_bytes - available_bytes) / 1073741824.0 AS UsedGB,
                    (total_bytes - available_bytes) * 100.0 / total_bytes AS UsedPct
                FROM sys.dm_os_volume_stats(DB_ID(), 1)";

            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 10 };
            await using var reader = await cmd.ExecuteReaderAsync(ct);

            if (!await reader.ReadAsync(ct))
                return new DiskMetricDto { Disponible = false, MensajeError = "Sin datos de volumen SQL Server." };

            double totalGB     = reader.GetDouble(0);
            double availableGB = reader.GetDouble(1);
            double usadoGB     = reader.GetDouble(2);
            double usedPct     = reader.GetDouble(3);

            return new DiskMetricDto
            {
                TotalGB       = Math.Round(totalGB,     2),
                UsadoGB       = Math.Round(usadoGB,     2),
                LibreGB       = Math.Round(availableGB, 2),
                PorcentajeUso = Math.Round(usedPct,     1),
                Estado        = GetEstado(usedPct),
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
