using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class SituacionActualRepository : BaseRepository, ISituacionActualRepository
{
    public SituacionActualRepository(IConfiguration configuration) : base(configuration)
    {
    }

    public async Task<IReadOnlyList<SituacionActual>> ListarPorEmpresaAsync(int empresaId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                SituacionActualId,
                EmpresaId,
                Tienda,
                Reg,
                Nombre,
                Area,
                Situacion,
                FechaInicio,
                FechaFin,
                Meses,
                Mensual,
                TotalSoles,
                TotalDolares,
                ACuenta,
                SaldoSoles,
                SaldoDolares,
                R1,
                R2,
                R3,
                R3Soles,
                R3Dolares,
                Periodo,
                Vencimiento,
                Estado,
                CreatedAt
            FROM dbo.SituacionActual
            WHERE EmpresaId = @EmpresaId
            ORDER BY Tienda, Reg;
            """;

        var items = new List<SituacionActual>();

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(Map(reader));
        }

        return items;
    }

    public async Task<IReadOnlyList<SituacionActual>> ListarPorTiendaAsync(int empresaId, string tienda, CancellationToken cancellationToken = default)
    {
        var tiendaNormalizada = tienda.Trim();
        int? tiendaNumerica = int.TryParse(tiendaNormalizada, out var tiendaNumero) ? tiendaNumero : null;

        const string sql = """
            SELECT
                sa.SituacionActualId,
                sa.EmpresaId,
                sa.Tienda,
                sa.Reg,
                sa.Nombre,
                sa.Area,
                sa.Situacion,
                sa.FechaInicio,
                sa.FechaFin,
                sa.Meses,
                sa.Mensual,
                sa.TotalSoles,
                sa.TotalDolares,
                sa.ACuenta,
                sa.SaldoSoles,
                sa.SaldoDolares,
                sa.R1,
                sa.R2,
                sa.R3,
                sa.R3Soles,
                sa.R3Dolares,
                sa.Periodo,
                sa.Vencimiento,
                sa.Estado,
                sa.CreatedAt,
                COALESCE(p.Moneda, '') AS Moneda
            FROM dbo.SituacionActual sa
            LEFT JOIN dbo.PadronActivo p
              ON p.EmpresaId = sa.EmpresaId
             AND LTRIM(RTRIM(p.Puesto)) = LTRIM(RTRIM(sa.Tienda))
             AND (p.Reg = sa.Reg OR (p.Reg IS NULL AND sa.Reg IS NULL))
             AND ISNULL(p.Activo, '') <> 'N'
            WHERE sa.EmpresaId = @EmpresaId
              AND (sa.Tienda = @Tienda OR (@TiendaNumero IS NOT NULL AND TRY_CAST(sa.Tienda AS INT) = @TiendaNumero))
            ORDER BY sa.Reg;
            """;

        var items = new List<SituacionActual>();

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Tienda", tiendaNormalizada);
        command.Parameters.AddWithValue("@TiendaNumero", (object?)tiendaNumerica ?? DBNull.Value);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(Map(reader));
        }

        return items;
    }

    public async Task<IReadOnlyList<SituacionActual>> ListarRelacionPadronAsync(int empresaId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                COALESCE(s.SituacionActualId, 0) AS SituacionActualId,
                p.EmpresaId,
                p.Puesto AS Tienda,
                COALESCE(p.Reg, 0) AS Reg,
                COALESCE(s.Nombre, p.Nombre, '') AS Nombre,
                COALESCE(s.Area, 0) AS Area,
                s.Situacion,
                s.FechaInicio,
                s.FechaFin,
                COALESCE(s.Meses, 0) AS Meses,
                COALESCE(s.Mensual, p.PagoMensual, 0) AS Mensual,
                COALESCE(s.TotalSoles, 0) AS TotalSoles,
                COALESCE(s.TotalDolares, 0) AS TotalDolares,
                COALESCE(s.ACuenta, 0) AS ACuenta,
                COALESCE(s.SaldoSoles, 0) AS SaldoSoles,
                COALESCE(s.SaldoDolares, 0) AS SaldoDolares,
                COALESCE(s.R1, 0) AS R1,
                COALESCE(s.R2, 0) AS R2,
                COALESCE(s.R3, 0) AS R3,
                COALESCE(s.R3Soles, 0) AS R3Soles,
                COALESCE(s.R3Dolares, 0) AS R3Dolares,
                COALESCE(s.Periodo, 0) AS Periodo,
                s.Vencimiento,
                COALESCE(s.Estado, '') AS Estado,
                COALESCE(s.CreatedAt, CAST('1900-01-01' AS datetime)) AS CreatedAt
            FROM dbo.PadronActivo p
            LEFT JOIN dbo.SituacionActual s
              ON s.EmpresaId = p.EmpresaId
                         AND s.Tienda = p.Puesto
             AND (s.Reg = p.Reg OR (s.Reg IS NULL AND p.Reg IS NULL))
            WHERE p.EmpresaId = @EmpresaId
                            AND (p.Activo IS NULL OR p.Activo = '' OR p.Activo <> 'N')
                            AND p.Nombre <> 'LIBRE'
            ORDER BY p.Puesto, p.Reg;
            """;

        var items = new List<SituacionActual>();

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(Map(reader));
        }

        return items;
    }

    public async Task<IReadOnlyList<SituacionActual>> ListarPorRegAsync(int empresaId, int reg, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                SituacionActualId,
                EmpresaId,
                Tienda,
                Reg,
                Nombre,
                Area,
                Situacion,
                FechaInicio,
                FechaFin,
                Meses,
                Mensual,
                TotalSoles,
                TotalDolares,
                ACuenta,
                SaldoSoles,
                SaldoDolares,
                R1,
                R2,
                R3,
                R3Soles,
                R3Dolares,
                Periodo,
                Vencimiento,
                Estado,
                CreatedAt
            FROM dbo.SituacionActual
            WHERE EmpresaId = @EmpresaId
              AND Reg = @Reg
            ORDER BY Tienda;
            """;

        var items = new List<SituacionActual>();

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Reg", reg);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(Map(reader));
        }

        return items;
    }

    private static SituacionActual Map(SqlDataReader reader)
    {
        int monedaOrdinal = -1;
        try { monedaOrdinal = reader.GetOrdinal("Moneda"); } catch { /* column absent in some queries */ }

        return new SituacionActual
        {
            SituacionActualId = reader.GetInt32(reader.GetOrdinal("SituacionActualId")),
            EmpresaId = reader.GetInt32(reader.GetOrdinal("EmpresaId")),
            Tienda = reader.GetString(reader.GetOrdinal("Tienda")),
            Reg = reader.IsDBNull(reader.GetOrdinal("Reg")) ? 0 : reader.GetInt32(reader.GetOrdinal("Reg")),
            Nombre = reader.IsDBNull(reader.GetOrdinal("Nombre")) ? string.Empty : reader.GetString(reader.GetOrdinal("Nombre")),
            Area = reader.GetDecimal(reader.GetOrdinal("Area")),
            Situacion = reader.IsDBNull(reader.GetOrdinal("Situacion")) ? null : reader.GetString(reader.GetOrdinal("Situacion")),
            FechaInicio = reader.IsDBNull(reader.GetOrdinal("FechaInicio")) ? null : reader.GetDateTime(reader.GetOrdinal("FechaInicio")),
            FechaFin = reader.IsDBNull(reader.GetOrdinal("FechaFin")) ? null : reader.GetDateTime(reader.GetOrdinal("FechaFin")),
            Meses = reader.GetInt32(reader.GetOrdinal("Meses")),
            Mensual = reader.GetDecimal(reader.GetOrdinal("Mensual")),
            TotalSoles = reader.GetDecimal(reader.GetOrdinal("TotalSoles")),
            TotalDolares = reader.GetDecimal(reader.GetOrdinal("TotalDolares")),
            ACuenta = reader.GetDecimal(reader.GetOrdinal("ACuenta")),
            SaldoSoles = reader.GetDecimal(reader.GetOrdinal("SaldoSoles")),
            SaldoDolares = reader.GetDecimal(reader.GetOrdinal("SaldoDolares")),
            R1 = reader.GetDecimal(reader.GetOrdinal("R1")),
            R2 = reader.GetDecimal(reader.GetOrdinal("R2")),
            R3 = reader.GetDecimal(reader.GetOrdinal("R3")),
            R3Soles = reader.GetDecimal(reader.GetOrdinal("R3Soles")),
            R3Dolares = reader.GetDecimal(reader.GetOrdinal("R3Dolares")),
            Periodo = reader.GetInt32(reader.GetOrdinal("Periodo")),
            Vencimiento = reader.IsDBNull(reader.GetOrdinal("Vencimiento")) ? null : reader.GetDateTime(reader.GetOrdinal("Vencimiento")),
            Estado = reader.GetString(reader.GetOrdinal("Estado")),
            CreatedAt = reader.GetDateTime(reader.GetOrdinal("CreatedAt")),
            Moneda = monedaOrdinal >= 0 && !reader.IsDBNull(monedaOrdinal) ? reader.GetString(monedaOrdinal) : null
        };
    }
}
