using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class PisoRepository : BaseRepository, IPisoRepository
{
    public PisoRepository(IConfiguration configuration) : base(configuration)
    {
    }

    public async Task<IReadOnlyList<Piso>> ListarPorEmpresaAsync(int empresaId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                PisoId,
                Nombre,
                Numero,
                Descripcion,
                EsSotano,
                TipoSotanoId,
                Estado,
                EmpresaId,
                FechaCreacion,
                FechaModificacion,
                CONVERT(bigint, RowVersion) AS Version
            FROM dbo.Piso
            WHERE EmpresaId = @EmpresaId
            ORDER BY Numero DESC;
            """;

        var pisos = new List<Piso>();

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            pisos.Add(MapPiso(reader));
        }

        return pisos;
    }

    public async Task<Piso?> ObtenerPorIdAsync(int pisoId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                PisoId,
                Nombre,
                Numero,
                Descripcion,
                EsSotano,
                TipoSotanoId,
                Estado,
                EmpresaId,
                FechaCreacion,
                FechaModificacion,
                CONVERT(bigint, RowVersion) AS Version
            FROM dbo.Piso
            WHERE PisoId = @PisoId;
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@PisoId", pisoId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (await reader.ReadAsync(cancellationToken))
        {
            return MapPiso(reader);
        }

        return null;
    }

    public async Task<int> CrearAsync(Piso piso, CancellationToken cancellationToken = default)
    {
        const string sql = """
            INSERT INTO dbo.Piso
                (Nombre, Numero, Descripcion, EsSotano, TipoSotanoId, Estado, EmpresaId, FechaCreacion)
            VALUES
                (@Nombre, @Numero, @Descripcion, @EsSotano, @TipoSotanoId, @Estado, @EmpresaId, SYSUTCDATETIME());

            SELECT CAST(SCOPE_IDENTITY() AS int);
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Nombre", piso.Nombre);
        command.Parameters.AddWithValue("@Numero", piso.Numero);
        command.Parameters.AddWithValue("@Descripcion", (object?)piso.Descripcion ?? DBNull.Value);
        command.Parameters.AddWithValue("@EsSotano", piso.EsSotano);
        command.Parameters.AddWithValue("@TipoSotanoId", (object?)piso.TipoSotanoId ?? DBNull.Value);
        command.Parameters.AddWithValue("@Estado", piso.Estado);
        command.Parameters.AddWithValue("@EmpresaId", piso.EmpresaId);

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(result);
    }

    public async Task<bool> ActualizarAsync(Piso piso, CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE dbo.Piso
            SET Nombre = @Nombre,
                Numero = @Numero,
                Descripcion = @Descripcion,
                EsSotano = @EsSotano,
                TipoSotanoId = @TipoSotanoId,
                Estado = @Estado,
                FechaModificacion = SYSUTCDATETIME()
            WHERE PisoId = @PisoId
              AND EmpresaId = @EmpresaId
              AND (@Version IS NULL OR CONVERT(bigint, RowVersion) = @Version);
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Nombre", piso.Nombre);
        command.Parameters.AddWithValue("@Numero", piso.Numero);
        command.Parameters.AddWithValue("@Descripcion", (object?)piso.Descripcion ?? DBNull.Value);
        command.Parameters.AddWithValue("@EsSotano", piso.EsSotano);
        command.Parameters.AddWithValue("@TipoSotanoId", (object?)piso.TipoSotanoId ?? DBNull.Value);
        command.Parameters.AddWithValue("@Estado", piso.Estado);
        command.Parameters.AddWithValue("@EmpresaId", piso.EmpresaId);
        command.Parameters.AddWithValue("@PisoId", piso.PisoId);
        command.Parameters.AddWithValue("@Version", (object?)piso.Version ?? DBNull.Value);

        var rows = await command.ExecuteNonQueryAsync(cancellationToken);
        if (rows == 0)
        {
            // S-32: ¿no existe, o la cambió otra persona?
            await ControlDeVersion.ComprobarAsync(
                connection, null, "Piso", "PisoId", piso.PisoId, piso.EmpresaId, piso.Version, "este piso", cancellationToken);
        }
        return rows > 0;
    }

    public async Task<bool> EliminarAsync(int pisoId, int empresaId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            DELETE FROM dbo.Piso
            WHERE PisoId = @PisoId
              AND EmpresaId = @EmpresaId;
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@PisoId", pisoId);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);

        var rows = await command.ExecuteNonQueryAsync(cancellationToken);
        return rows > 0;
    }

    public async Task<bool> ExisteNumeroAsync(int empresaId, int numero, int? excluirPisoId = null, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM dbo.Piso
            WHERE EmpresaId = @EmpresaId
              AND Numero = @Numero
              AND (@ExcluirPisoId IS NULL OR PisoId <> @ExcluirPisoId);
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Numero", numero);
        command.Parameters.AddWithValue("@ExcluirPisoId", (object?)excluirPisoId ?? DBNull.Value);

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(result) > 0;
    }

    public async Task<bool> ExisteNumeroEnRangoAsync(int empresaId, int minimo, int maximo, bool incluirPlantaBaja, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM dbo.Piso
            WHERE EmpresaId = @EmpresaId
              AND Numero BETWEEN @Minimo AND @Maximo;
            """;

        const string sqlWithoutZero = """
            SELECT COUNT(1)
            FROM dbo.Piso
            WHERE EmpresaId = @EmpresaId
              AND ((@Minimo <= -1 AND Numero BETWEEN @Minimo AND -1)
                OR (@Maximo >= 1 AND Numero BETWEEN 1 AND @Maximo));
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(incluirPlantaBaja ? sql : sqlWithoutZero, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Minimo", minimo);
        command.Parameters.AddWithValue("@Maximo", maximo);

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(result) > 0;
    }

    public async Task<IReadOnlyList<Piso>> CrearRangoAsync(int empresaId, int minimo, int maximo, bool incluirPlantaBaja, CancellationToken cancellationToken = default)
    {
        var pisos = new List<Piso>();

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var tx = await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            const string insertSql = """
                INSERT INTO dbo.Piso
                    (Nombre, Numero, Descripcion, EsSotano, TipoSotanoId, Estado, EmpresaId, FechaCreacion)
                VALUES
                    (@Nombre, @Numero, @Descripcion, @EsSotano, @TipoSotanoId, @Estado, @EmpresaId, SYSUTCDATETIME());
                """;

            for (var numero = minimo; numero <= maximo; numero++)
            {
                if (!incluirPlantaBaja && numero == 0)
                {
                    continue;
                }

                var nombre = numero < 0 ? $"Sotano {Math.Abs(numero)}" : numero == 0 ? "Planta Baja" : $"Piso {numero}";
                var esSotano = numero < 0;

                await using var insertCommand = new SqlCommand(insertSql, connection, (SqlTransaction)tx);
                insertCommand.Parameters.AddWithValue("@Nombre", nombre);
                insertCommand.Parameters.AddWithValue("@Numero", numero);
                insertCommand.Parameters.AddWithValue("@Descripcion", DBNull.Value);
                insertCommand.Parameters.AddWithValue("@EsSotano", esSotano);
                insertCommand.Parameters.AddWithValue("@TipoSotanoId", DBNull.Value);
                insertCommand.Parameters.AddWithValue("@Estado", true);
                insertCommand.Parameters.AddWithValue("@EmpresaId", empresaId);

                await insertCommand.ExecuteNonQueryAsync(cancellationToken);
            }

            const string selectSql = """
                SELECT
                    PisoId,
                    Nombre,
                    Numero,
                    Descripcion,
                    EsSotano,
                    TipoSotanoId,
                    Estado,
                    EmpresaId,
                    FechaCreacion,
                    FechaModificacion
                FROM dbo.Piso
                                WHERE EmpresaId = @EmpresaId
                                    AND Numero BETWEEN @Minimo AND @Maximo
                ORDER BY Numero DESC;
                """;

                        const string selectSqlWithoutZero = """
                                SELECT
                                        PisoId,
                                        Nombre,
                                        Numero,
                                        Descripcion,
                                        EsSotano,
                                        TipoSotanoId,
                                        Estado,
                                        EmpresaId,
                                        FechaCreacion,
                                        FechaModificacion
                                FROM dbo.Piso
                                WHERE EmpresaId = @EmpresaId
                                    AND ((@Minimo <= -1 AND Numero BETWEEN @Minimo AND -1)
                                        OR (@Maximo >= 1 AND Numero BETWEEN 1 AND @Maximo))
                                ORDER BY Numero DESC;
                                """;

                        await using var selectCommand = new SqlCommand(incluirPlantaBaja ? selectSql : selectSqlWithoutZero, connection, (SqlTransaction)tx);
            selectCommand.Parameters.AddWithValue("@EmpresaId", empresaId);
            selectCommand.Parameters.AddWithValue("@Minimo", minimo);
            selectCommand.Parameters.AddWithValue("@Maximo", maximo);

            await using (var reader = await selectCommand.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    pisos.Add(MapPiso(reader));
                }
            }

            await tx.CommitAsync(cancellationToken);
            return pisos;
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static Piso MapPiso(SqlDataReader reader)
    {
        return new Piso
        {
            PisoId = reader.GetInt32(reader.GetOrdinal("PisoId")),
            Nombre = reader.GetString(reader.GetOrdinal("Nombre")),
            Numero = reader.GetInt32(reader.GetOrdinal("Numero")),
            Descripcion = reader.IsDBNull(reader.GetOrdinal("Descripcion")) ? null : reader.GetString(reader.GetOrdinal("Descripcion")),
            EsSotano = reader.GetBoolean(reader.GetOrdinal("EsSotano")),
            TipoSotanoId = reader.IsDBNull(reader.GetOrdinal("TipoSotanoId")) ? null : reader.GetInt32(reader.GetOrdinal("TipoSotanoId")),
            Estado = reader.GetBoolean(reader.GetOrdinal("Estado")),
            EmpresaId = reader.GetInt32(reader.GetOrdinal("EmpresaId")),
            FechaCreacion = reader.GetDateTime(reader.GetOrdinal("FechaCreacion")),
            FechaModificacion = reader.IsDBNull(reader.GetOrdinal("FechaModificacion")) ? null : reader.GetDateTime(reader.GetOrdinal("FechaModificacion")),
            Version = ControlDeVersion.Leer(reader)
        };
    }
}
