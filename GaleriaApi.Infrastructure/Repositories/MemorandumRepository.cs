using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class MemorandumRepository : BaseRepository, IMemorandumRepository
{
    public MemorandumRepository(IConfiguration configuration) : base(configuration)
    {
    }

    public async Task<int> ObtenerSiguienteNumeroAsync(int empresaId, int anio, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SET XACT_ABORT ON;
            BEGIN TRAN;

            DECLARE @NextNumber int;

            UPDATE dbo.MemorandumCorrelativo WITH (UPDLOCK, HOLDLOCK)
            SET UltimoNumero = UltimoNumero + 1,
                UpdatedAt = SYSUTCDATETIME()
            OUTPUT INSERTED.UltimoNumero
            WHERE EmpresaId = @EmpresaId
              AND Anio = @Anio;

            IF @@ROWCOUNT = 0
            BEGIN
                INSERT INTO dbo.MemorandumCorrelativo (EmpresaId, Anio, UltimoNumero, UpdatedAt)
                VALUES (@EmpresaId, @Anio, 1, SYSUTCDATETIME());
                SET @NextNumber = 1;
            END
            ELSE
            BEGIN
                SELECT @NextNumber = UltimoNumero
                FROM dbo.MemorandumCorrelativo
                WHERE EmpresaId = @EmpresaId
                  AND Anio = @Anio;
            END

            COMMIT TRAN;
            SELECT @NextNumber AS Numero;
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Anio", anio);

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is int value ? value : Convert.ToInt32(result);
    }

    public async Task<IReadOnlyList<MemorandumPreviewItem>> ListarPreviewAsync(
        int empresaId,
        decimal r3Desde,
        decimal r3Hasta,
        bool soloEstadoSaldo,
        bool agruparSaldosVencidos,
        CancellationToken cancellationToken = default)
    {
        var sql = agruparSaldosVencidos ? BuildGroupedSql(soloEstadoSaldo) : BuildBaseSql(soloEstadoSaldo);

        var items = new List<MemorandumPreviewItem>();
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@R3Desde", r3Desde);
        command.Parameters.AddWithValue("@R3Hasta", r3Hasta);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(Map(reader));
        }

        return items;
    }

    private static string BuildBaseSql(bool soloEstadoSaldo)
    {
        var filtroEstado = soloEstadoSaldo ? "\n  AND Estado = 'SALDO'" : string.Empty;
        return """
        SELECT
            Tienda,
            Reg,
            Nombre,
            Mensual,
            FechaInicio,
            FechaFin,
            Meses,
            TotalSoles,
            TotalDolares,
            ACuenta,
            SaldoSoles,
            SaldoDolares,
            Estado,
            R1,
            R2,
            R3,
            Periodo,
            R3Soles,
            R3Dolares,
            CAST(CASE WHEN SaldoSoles > 0 THEN SaldoSoles ELSE SaldoDolares END AS decimal(18,2)) AS Deuda,
            CAST(NULL AS decimal(18,2)) AS Xxffinal
        FROM dbo.SituacionActual
        WHERE EmpresaId = @EmpresaId
        """ + filtroEstado + """
          AND Periodo > 0
          AND R3 >= @R3Desde
          AND R3 <= @R3Hasta
        ORDER BY Nombre, R3;
        """;
    }

    private static string BuildGroupedSql(bool soloEstadoSaldo)
    {
        var filtroEstado = soloEstadoSaldo ? "\n      AND Estado = 'SALDO'" : string.Empty;
        return """
        WITH base AS (
            SELECT
                Tienda,
                Reg,
                Nombre,
                Mensual,
                FechaInicio,
                FechaFin,
                Meses,
                TotalSoles,
                TotalDolares,
                ACuenta,
                SaldoSoles,
                SaldoDolares,
                Estado,
                R1,
                R2,
                R3,
                Periodo,
                R3Soles,
                R3Dolares,
                CAST(CASE WHEN SaldoSoles > 0 THEN SaldoSoles ELSE SaldoDolares END AS decimal(18,2)) AS Deuda,
                ROW_NUMBER() OVER (PARTITION BY Nombre ORDER BY R3 DESC, Reg DESC) AS rn
            FROM dbo.SituacionActual
            WHERE EmpresaId = @EmpresaId
        """ + filtroEstado + """
              AND Periodo > 0
              AND R3 >= @R3Desde
              AND R3 <= @R3Hasta
        )
        SELECT
            Tienda,
            Reg,
            Nombre,
            Mensual,
            FechaInicio,
            FechaFin,
            Meses,
            TotalSoles,
            TotalDolares,
            ACuenta,
            SaldoSoles,
            SaldoDolares,
            Estado,
            R1,
            R2,
            R3,
            Periodo,
            R3Soles,
            R3Dolares,
            Deuda,
            CAST(R3 * Mensual AS decimal(18,2)) AS Xxffinal
        FROM base
        WHERE rn = 1
        ORDER BY Nombre;
        """;
    }

    private static MemorandumPreviewItem Map(SqlDataReader reader)
    {
        return new MemorandumPreviewItem
        {
            Tienda = reader.GetString(reader.GetOrdinal("Tienda")),
            Reg = reader.GetInt32(reader.GetOrdinal("Reg")),
            Nombre = reader.GetString(reader.GetOrdinal("Nombre")),
            Mensual = reader.GetDecimal(reader.GetOrdinal("Mensual")),
            FechaInicio = reader.IsDBNull(reader.GetOrdinal("FechaInicio")) ? null : reader.GetDateTime(reader.GetOrdinal("FechaInicio")),
            FechaFin = reader.IsDBNull(reader.GetOrdinal("FechaFin")) ? null : reader.GetDateTime(reader.GetOrdinal("FechaFin")),
            Meses = reader.GetInt32(reader.GetOrdinal("Meses")),
            TotalSoles = reader.GetDecimal(reader.GetOrdinal("TotalSoles")),
            TotalDolares = reader.GetDecimal(reader.GetOrdinal("TotalDolares")),
            ACuenta = reader.GetDecimal(reader.GetOrdinal("ACuenta")),
            SaldoSoles = reader.GetDecimal(reader.GetOrdinal("SaldoSoles")),
            SaldoDolares = reader.GetDecimal(reader.GetOrdinal("SaldoDolares")),
            Estado = reader.GetString(reader.GetOrdinal("Estado")),
            R1 = reader.GetDecimal(reader.GetOrdinal("R1")),
            R2 = reader.GetDecimal(reader.GetOrdinal("R2")),
            R3 = reader.GetDecimal(reader.GetOrdinal("R3")),
            Periodo = reader.GetInt32(reader.GetOrdinal("Periodo")),
            R3Soles = reader.GetDecimal(reader.GetOrdinal("R3Soles")),
            R3Dolares = reader.GetDecimal(reader.GetOrdinal("R3Dolares")),
            Deuda = reader.GetDecimal(reader.GetOrdinal("Deuda")),
            Xxffinal = reader.IsDBNull(reader.GetOrdinal("Xxffinal")) ? null : reader.GetDecimal(reader.GetOrdinal("Xxffinal"))
        };
    }
}
