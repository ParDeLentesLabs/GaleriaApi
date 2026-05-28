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
        const string padronSql = """
            SELECT TOP 1 DNI, RUC, Nombre
            FROM dbo.Padron
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(Puesto)) = @Tienda
              AND ISNULL(Activo,'') <> 'N';
            """;

        const string insertSql = """
            INSERT INTO dbo.Movimiento
                (EmpresaId, Op, Concepto, Codigo, Reg, Piso,
                 Fecha, FechaVen1, FInicio, FFinal,
                 MontoS, MontoD, Moneda, Grupo,
                 DNI, Afiliado, RUC,
                 Mes, Anno, Estado, FechaCreacion)
            VALUES
                (@EmpresaId, 'I', 'ALQUILER', @Codigo, @Reg, @Piso,
                 @FechaVencimiento, @FechaVencimiento, @FInicio, @FFinal,
                 @MontoS, @MontoD, @Moneda, 'ALQUILER',
                 @DNI, @Afiliado, @RUC,
                 @Mes, @Anno, 0, GETDATE());
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        int inserted = 0;
        foreach (var linea in lineas)
        {
            // Lookup DNI, Nombre, RUC desde Padron
            string? dni = null, afiliado = null, ruc = null;
            await using (var padronCmd = new SqlCommand(padronSql, connection))
            {
                padronCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                padronCmd.Parameters.AddWithValue("@Tienda", linea.Tienda);
                await using var pr = await padronCmd.ExecuteReaderAsync(cancellationToken);
                if (await pr.ReadAsync(cancellationToken))
                {
                    dni      = pr.IsDBNull(0) ? null : pr.GetString(0);
                    ruc      = pr.IsDBNull(1) ? null : pr.GetString(1);
                    afiliado = pr.IsDBNull(2) ? null : pr.GetString(2);
                }
            }

            bool esDolares = linea.Moneda.Equals("DOLARES", StringComparison.OrdinalIgnoreCase);

            await using var command = new SqlCommand(insertSql, connection);
            command.Parameters.AddWithValue("@EmpresaId", linea.EmpresaId);
            command.Parameters.AddWithValue("@Codigo", linea.Tienda);
            command.Parameters.AddWithValue("@Reg", (object?)linea.Reg ?? DBNull.Value);
            command.Parameters.AddWithValue("@Piso", (object?)linea.Piso ?? DBNull.Value);
            command.Parameters.AddWithValue("@FechaVencimiento", linea.FechaVencimiento);
            command.Parameters.AddWithValue("@FInicio", linea.Desde);
            command.Parameters.AddWithValue("@FFinal", linea.Hasta);
            command.Parameters.AddWithValue("@MontoS", esDolares ? DBNull.Value : (object)linea.Importe);
            command.Parameters.AddWithValue("@MontoD", esDolares ? (object)linea.Importe : DBNull.Value);
            command.Parameters.AddWithValue("@Moneda", linea.Moneda);
            command.Parameters.AddWithValue("@DNI", (object?)dni ?? DBNull.Value);
            command.Parameters.AddWithValue("@Afiliado", (object?)afiliado ?? DBNull.Value);
            command.Parameters.AddWithValue("@RUC", (object?)ruc ?? DBNull.Value);
            command.Parameters.AddWithValue("@Mes", linea.Mes);
            command.Parameters.AddWithValue("@Anno", linea.Anno);
            inserted += await command.ExecuteNonQueryAsync(cancellationToken);
        }

        return inserted;
    }
}
