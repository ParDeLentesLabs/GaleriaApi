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
              AND Tienda = @Tienda
            ORDER BY Reg;
            """;

        var items = new List<SituacionActual>();

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Tienda", tienda);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(Map(reader));
        }

        return items;
    }

    private static SituacionActual Map(SqlDataReader reader)
    {
        return new SituacionActual
        {
            SituacionActualId = reader.GetInt32(reader.GetOrdinal("SituacionActualId")),
            EmpresaId = reader.GetInt32(reader.GetOrdinal("EmpresaId")),
            Tienda = reader.GetString(reader.GetOrdinal("Tienda")),
            Reg = reader.GetInt32(reader.GetOrdinal("Reg")),
            Nombre = reader.GetString(reader.GetOrdinal("Nombre")),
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
            CreatedAt = reader.GetDateTime(reader.GetOrdinal("CreatedAt"))
        };
    }
}
