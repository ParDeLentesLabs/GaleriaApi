using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>
/// Numeración y registro de los memorándums. El número ya no se consume al abrir la pantalla (se
/// gastaban números en cada vistazo): se reserva al emitir, junto con el registro de lo que se
/// imprimió, para poder reimprimirlo igual y saber a quién se le escribió.
/// </summary>
public sealed class MemorandumRepository : BaseRepository, IMemorandumRepository
{
    public MemorandumRepository(IConfiguration configuration) : base(configuration)
    {
    }

    public async Task<int> ObtenerSiguienteNumeroAsync(int empresaId, int anio, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT ISNULL((SELECT TOP 1 UltimoNumero
                           FROM dbo.MemorandumCorrelativo
                           WHERE EmpresaId = @EmpresaId AND Anio = @Anio), 0) + 1;
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Anio", anio);
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
    }

    public async Task<int> EmitirAsync(MemorandumEmision emision, int? numeroCorrelativo, CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await EsquemaFase2.AsegurarAsync(connection, cancellationToken);

        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            // El mismo número dos veces en el año confunde al inquilino y a la oficina.
            await using (var cmd = new SqlCommand("""
                SELECT TOP 1 Fecha
                FROM dbo.MemorandumEmision WITH (UPDLOCK, HOLDLOCK)
                WHERE EmpresaId = @EmpresaId AND Anio = @Anio
                  AND UPPER(LTRIM(RTRIM(Numero))) = UPPER(LTRIM(RTRIM(@Numero)));
                """, connection, tx))
            {
                cmd.Parameters.AddWithValue("@EmpresaId", emision.EmpresaId);
                cmd.Parameters.AddWithValue("@Anio", emision.Anio);
                cmd.Parameters.AddWithValue("@Numero", emision.Numero);
                var usado = await cmd.ExecuteScalarAsync(cancellationToken);
                if (usado is DateTime fecha)
                {
                    throw new InvalidOperationException(
                        $"El memorándum N° {emision.Numero} ya se emitió el {fecha:dd/MM/yyyy}. "
                        + "Reimprímalo desde «Emitidos» o use otro número.");
                }
            }

            if (numeroCorrelativo is > 0)
            {
                await using var cmd = new SqlCommand("""
                    UPDATE dbo.MemorandumCorrelativo WITH (UPDLOCK, HOLDLOCK)
                    SET UltimoNumero = CASE WHEN UltimoNumero < @Numero THEN @Numero ELSE UltimoNumero END,
                        UpdatedAt = SYSUTCDATETIME()
                    WHERE EmpresaId = @EmpresaId AND Anio = @Anio;

                    IF @@ROWCOUNT = 0
                        INSERT INTO dbo.MemorandumCorrelativo (EmpresaId, Anio, UltimoNumero, UpdatedAt)
                        VALUES (@EmpresaId, @Anio, @Numero, SYSUTCDATETIME());
                    """, connection, tx);
                cmd.Parameters.AddWithValue("@EmpresaId", emision.EmpresaId);
                cmd.Parameters.AddWithValue("@Anio", emision.Anio);
                cmd.Parameters.AddWithValue("@Numero", numeroCorrelativo.Value);
                await cmd.ExecuteNonQueryAsync(cancellationToken);
            }

            int id;
            await using (var cmd = new SqlCommand("""
                INSERT INTO dbo.MemorandumEmision
                    (EmpresaId, Tipo, Anio, Numero, Fecha, Periodo, Criterio, Nota, Cartas,
                     TotalSoles, TotalDolares, Contenido, Usuario)
                OUTPUT INSERTED.MemorandumEmisionId
                VALUES
                    (@EmpresaId, @Tipo, @Anio, @Numero, @Fecha, @Periodo, @Criterio, @Nota, @Cartas,
                     @TotalSoles, @TotalDolares, @Contenido, @Usuario);
                """, connection, tx))
            {
                cmd.Parameters.AddWithValue("@EmpresaId", emision.EmpresaId);
                cmd.Parameters.AddWithValue("@Tipo", emision.Tipo);
                cmd.Parameters.AddWithValue("@Anio", emision.Anio);
                cmd.Parameters.AddWithValue("@Numero", emision.Numero);
                cmd.Parameters.Add("@Fecha", System.Data.SqlDbType.Date).Value = emision.Fecha.Date;
                cmd.Parameters.AddWithValue("@Periodo", (object?)emision.Periodo ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Criterio", (object?)Recortar(emision.Criterio, 400) ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Nota", (object?)Recortar(emision.Nota, 1000) ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Cartas", emision.Cartas);
                cmd.Parameters.AddWithValue("@TotalSoles", emision.TotalSoles);
                cmd.Parameters.AddWithValue("@TotalDolares", emision.TotalDolares);
                cmd.Parameters.Add("@Contenido", System.Data.SqlDbType.NVarChar, -1).Value = emision.Contenido;
                cmd.Parameters.AddWithValue("@Usuario", (object?)Recortar(emision.Usuario, 100) ?? DBNull.Value);
                id = Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken));
            }

            foreach (var carta in emision.Destinatarios)
            {
                await using var cmd = new SqlCommand("""
                    INSERT INTO dbo.MemorandumCarta
                        (MemorandumEmisionId, EmpresaId, Clave, Nombre, Tiendas, Regs, TotalSoles, TotalDolares)
                    VALUES
                        (@Id, @EmpresaId, @Clave, @Nombre, @Tiendas, @Regs, @TotalSoles, @TotalDolares);
                    """, connection, tx);
                cmd.Parameters.AddWithValue("@Id", id);
                cmd.Parameters.AddWithValue("@EmpresaId", emision.EmpresaId);
                cmd.Parameters.AddWithValue("@Clave", Recortar(carta.Clave, 120) ?? string.Empty);
                cmd.Parameters.AddWithValue("@Nombre", (object?)Recortar(carta.Nombre, 200) ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Tiendas", (object?)Recortar(carta.Tiendas, 400) ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Regs", (object?)Recortar(carta.Regs, 400) ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@TotalSoles", carta.TotalSoles);
                cmd.Parameters.AddWithValue("@TotalDolares", carta.TotalDolares);
                await cmd.ExecuteNonQueryAsync(cancellationToken);
            }

            await tx.CommitAsync(cancellationToken);
            return id;
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }


    public async Task<IReadOnlyDictionary<string, MemorandumPrevio>> ObtenerUltimosPorClaveAsync(
        int empresaId, string tipo, IReadOnlyCollection<string> claves, CancellationToken cancellationToken = default)
    {
        var resultado = new Dictionary<string, MemorandumPrevio>(StringComparer.OrdinalIgnoreCase);
        if (claves.Count == 0) return resultado;

        // Una sola consulta con todas las claves: la carta más reciente de cada inquilino.
        var parametros = claves.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var listaSql = string.Join(", ", parametros.Select((_, i) => $"@c{i}"));

        var sql = $"""
            SELECT x.Clave, x.MemorandumEmisionId, x.Numero, x.Fecha, x.TotalSoles, x.TotalDolares
            FROM (
                SELECT ca.Clave, e.MemorandumEmisionId, e.Numero, e.Fecha, ca.TotalSoles, ca.TotalDolares,
                       ROW_NUMBER() OVER (PARTITION BY ca.Clave ORDER BY e.Fecha DESC, e.MemorandumEmisionId DESC) AS n
                FROM dbo.MemorandumCarta ca
                JOIN dbo.MemorandumEmision e ON e.MemorandumEmisionId = ca.MemorandumEmisionId
                WHERE ca.EmpresaId = @EmpresaId
                  AND UPPER(LTRIM(RTRIM(e.Tipo))) = UPPER(@Tipo)
                  AND ca.Clave IN ({listaSql})
            ) x
            WHERE x.n = 1;
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await EsquemaFase2.AsegurarAsync(connection, cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Tipo", tipo);
        for (var i = 0; i < parametros.Count; i++)
        {
            command.Parameters.AddWithValue($"@c{i}", parametros[i]);
        }

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            resultado[reader.GetString(0)] = new MemorandumPrevio
            {
                MemorandumEmisionId = reader.GetInt32(1),
                Numero = reader.GetString(2),
                Fecha = reader.GetDateTime(3),
                TotalSoles = reader.GetDecimal(4),
                TotalDolares = reader.GetDecimal(5),
            };
        }
        return resultado;
    }

    public async Task<IReadOnlyList<MemorandumEmision>> ListarEmisionesAsync(
        int empresaId, int? anio, string? tipo, CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await EsquemaFase2.AsegurarAsync(connection, cancellationToken);

        await using var cmd = new SqlCommand("""
            SELECT MemorandumEmisionId, Tipo, Anio, Numero, Fecha, Periodo, Criterio, Nota, Cartas,
                   TotalSoles, TotalDolares, Usuario, FechaRegistro
            FROM dbo.MemorandumEmision
            WHERE EmpresaId = @EmpresaId
              AND (@Anio IS NULL OR Anio = @Anio)
              AND (@Tipo IS NULL OR Tipo = @Tipo)
            ORDER BY FechaRegistro DESC, MemorandumEmisionId DESC;
            """, connection);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Anio", (object?)anio ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Tipo", string.IsNullOrWhiteSpace(tipo) ? DBNull.Value : tipo.Trim().ToUpperInvariant());

        var items = new List<MemorandumEmision>();
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await r.ReadAsync(cancellationToken))
        {
            items.Add(LeerCabecera(r, empresaId));
        }
        return items;
    }

    public async Task<MemorandumEmision?> ObtenerEmisionAsync(int empresaId, int memorandumEmisionId, CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await EsquemaFase2.AsegurarAsync(connection, cancellationToken);

        await using var cmd = new SqlCommand("""
            SELECT MemorandumEmisionId, Tipo, Anio, Numero, Fecha, Periodo, Criterio, Nota, Cartas,
                   TotalSoles, TotalDolares, Usuario, FechaRegistro, Contenido
            FROM dbo.MemorandumEmision
            WHERE EmpresaId = @EmpresaId AND MemorandumEmisionId = @Id;
            """, connection);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Id", memorandumEmisionId);

        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await r.ReadAsync(cancellationToken))
        {
            return null;
        }

        var emision = LeerCabecera(r, empresaId);
        emision.Contenido = r.GetString(13);
        return emision;
    }

    private static MemorandumEmision LeerCabecera(SqlDataReader r, int empresaId) => new()
    {
        MemorandumEmisionId = r.GetInt32(0),
        EmpresaId = empresaId,
        Tipo = r.GetString(1),
        Anio = r.GetInt32(2),
        Numero = r.GetString(3),
        Fecha = r.GetDateTime(4),
        Periodo = r.IsDBNull(5) ? null : r.GetString(5),
        Criterio = r.IsDBNull(6) ? null : r.GetString(6),
        Nota = r.IsDBNull(7) ? null : r.GetString(7),
        Cartas = r.GetInt32(8),
        TotalSoles = r.GetDecimal(9),
        TotalDolares = r.GetDecimal(10),
        Usuario = r.IsDBNull(11) ? null : r.GetString(11),
        FechaRegistro = r.GetDateTime(12),
    };

    private static string? Recortar(string? valor, int largo)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var v = valor.Trim();
        return v.Length <= largo ? v : v[..largo];
    }
}
