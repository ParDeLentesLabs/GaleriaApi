using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class DeudaRepository : BaseRepository, IDeudaRepository
{
    public DeudaRepository(IConfiguration configuration) : base(configuration)
    {
    }

    public async Task<int> GenerarLoteAsync(int empresaId, IReadOnlyList<DeudaLinea> lineas, CancellationToken cancellationToken = default)
    {
        const string sql = """
            INSERT INTO dbo.Movimiento
                (EmpresaId, Op, Concepto, Codigo, Reg, Piso,
                 Fecha, FechaVen1, FInicio, FFinal,
                 MontoS, Moneda, Mes, Anno, Estado, FechaCreacion)
            VALUES
                (@EmpresaId, 'I', 'ALQUILER', @Codigo, @Reg, @Piso,
                 @FechaVencimiento, @FechaVencimiento, @FInicio, @FFinal,
                 @Importe, @Moneda, @Mes, @Anno, 0, GETDATE());
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        int inserted = 0;
        foreach (var linea in lineas)
        {
            await using var command = new SqlCommand(sql, connection);
            command.Parameters.AddWithValue("@EmpresaId", linea.EmpresaId);
            command.Parameters.AddWithValue("@Codigo", linea.Tienda);
            command.Parameters.AddWithValue("@Reg", (object?)linea.Reg ?? DBNull.Value);
            command.Parameters.AddWithValue("@Piso", (object?)linea.Piso ?? DBNull.Value);
            command.Parameters.AddWithValue("@FechaVencimiento", linea.FechaVencimiento);
            command.Parameters.AddWithValue("@FInicio", linea.Desde);
            command.Parameters.AddWithValue("@FFinal", linea.Hasta);
            command.Parameters.AddWithValue("@Importe", linea.Importe);
            command.Parameters.AddWithValue("@Moneda", linea.Moneda);
            command.Parameters.AddWithValue("@Mes", linea.Mes);
            command.Parameters.AddWithValue("@Anno", linea.Anno);
            inserted += await command.ExecuteNonQueryAsync(cancellationToken);
        }

        return inserted;
    }
}
