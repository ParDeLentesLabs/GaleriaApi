using System.Data;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>
/// dbo.TipoCambioDia: el valor que escribe la oficina cada día. Guardar de nuevo no pisa lo
/// anterior; deja la fila previa como histórico (Vigente = 0) y agrega la nueva.
/// </summary>
public sealed class TipoCambioDiaRepository : BaseRepository, ITipoCambioDiaRepository
{
    public TipoCambioDiaRepository(IConfiguration configuration) : base(configuration) { }

    private const string Columnas =
        "TipoCambioDiaId, EmpresaId, Fecha, Valor, Vigente, Usuario, Observacion, FechaRegistro";

    public async Task<TipoCambioDia?> ObtenerVigenteAsync(int empresaId, DateTime fecha, CancellationToken ct = default)
    {
        var sql = $"""
            SELECT TOP 1 {Columnas}
            FROM dbo.TipoCambioDia
            WHERE EmpresaId = @EmpresaId AND Fecha = @Fecha AND Vigente = 1
            ORDER BY TipoCambioDiaId DESC;
            """;

        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.Add("@Fecha", SqlDbType.Date).Value = fecha.Date;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? Map(r) : null;
    }

    public async Task<TipoCambioDia?> ObtenerPorIdAsync(int empresaId, int tipoCambioDiaId, CancellationToken ct = default)
    {
        var sql = $"""
            SELECT {Columnas}
            FROM dbo.TipoCambioDia
            WHERE EmpresaId = @EmpresaId AND TipoCambioDiaId = @Id;
            """;

        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Id", tipoCambioDiaId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? Map(r) : null;
    }

    public async Task<IReadOnlyList<TipoCambioDia>> ListarAsync(
        int empresaId, DateTime? desde, DateTime? hasta, bool soloVigentes, int take, CancellationToken ct = default)
    {
        var filtros = (desde.HasValue ? " AND Fecha >= @Desde" : "")
                    + (hasta.HasValue ? " AND Fecha <= @Hasta" : "")
                    + (soloVigentes ? " AND Vigente = 1" : "");

        var sql = $"""
            SELECT TOP (@Take) {Columnas}
            FROM dbo.TipoCambioDia
            WHERE EmpresaId = @EmpresaId{filtros}
            ORDER BY Fecha DESC, TipoCambioDiaId DESC;
            """;

        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Take", take <= 0 ? 200 : Math.Min(take, 1000));
        if (desde.HasValue) cmd.Parameters.Add("@Desde", SqlDbType.Date).Value = desde.Value.Date;
        if (hasta.HasValue) cmd.Parameters.Add("@Hasta", SqlDbType.Date).Value = hasta.Value.Date;

        var lista = new List<TipoCambioDia>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lista.Add(Map(r));
        return lista;
    }

    public async Task<TipoCambioDia?> RegistrarAsync(
        int empresaId, DateTime fecha, decimal valor, string? usuario, string? observacion,
        bool soloSiNoHay = false, CancellationToken ct = default)
    {
        // En una sola transacción: la corrección anterior deja de ser la vigente y entra la nueva.
        var sql = $"""
            UPDATE dbo.TipoCambioDia
            SET Vigente = 0
            WHERE EmpresaId = @EmpresaId AND Fecha = @Fecha AND Vigente = 1;

            INSERT INTO dbo.TipoCambioDia (EmpresaId, Fecha, Valor, Vigente, Usuario, Observacion, FechaRegistro)
            VALUES (@EmpresaId, @Fecha, @Valor, 1, @Usuario, @Observacion, SYSDATETIME());

            SELECT {Columnas}
            FROM dbo.TipoCambioDia
            WHERE TipoCambioDiaId = CAST(SCOPE_IDENTITY() AS int);
            """;

        await using var conn = await AbrirAsync(ct);
        await EsquemaFase2.AsegurarAsync(conn, ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            if (soloSiNoHay)
            {
                // Con el candado puesto hasta el final de la transacción: si dos cajeros lo cargan
                // a la vez, el segundo espera, ve el del primero y no lo pisa.
                const string yaHay = """
                    SELECT COUNT(1)
                    FROM dbo.TipoCambioDia WITH (UPDLOCK, HOLDLOCK)
                    WHERE EmpresaId = @EmpresaId AND Fecha = @Fecha AND Vigente = 1;
                    """;
                await using var chk = new SqlCommand(yaHay, conn, tx);
                chk.Parameters.AddWithValue("@EmpresaId", empresaId);
                chk.Parameters.Add("@Fecha", SqlDbType.Date).Value = fecha.Date;
                if (Convert.ToInt32(await chk.ExecuteScalarAsync(ct)) > 0)
                {
                    await tx.RollbackAsync(ct);
                    return null;
                }
            }

            await using var cmd = new SqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.Add("@Fecha", SqlDbType.Date).Value = fecha.Date;
            cmd.Parameters.Add("@Valor", SqlDbType.Decimal).Value = valor;
            cmd.Parameters["@Valor"].Precision = 10;
            cmd.Parameters["@Valor"].Scale = 4;
            cmd.Parameters.AddWithValue("@Usuario", (object?)usuario ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Observacion", (object?)observacion ?? DBNull.Value);

            TipoCambioDia creado;
            await using (var r = await cmd.ExecuteReaderAsync(ct))
            {
                if (!await r.ReadAsync(ct))
                    throw new InvalidOperationException("No se pudo guardar el tipo de cambio del día.");
                creado = Map(r);
            }

            await tx.CommitAsync(ct);
            return creado;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private async Task<SqlConnection> AbrirAsync(CancellationToken ct)
    {
        var conn = CreateConnection();
        await conn.OpenAsync(ct);
        return conn;
    }

    private static TipoCambioDia Map(SqlDataReader r) => new()
    {
        TipoCambioDiaId = r.GetInt32(0),
        EmpresaId       = r.GetInt32(1),
        Fecha           = r.GetDateTime(2),
        Valor           = r.GetDecimal(3),
        Vigente         = r.GetBoolean(4),
        Usuario         = r.IsDBNull(5) ? null : r.GetString(5),
        Observacion     = r.IsDBNull(6) ? null : r.GetString(6),
        // El servidor guarda en UTC: se marca como tal para que el navegador lo muestre en
        // hora de Lima y no cinco horas adelantado.
        FechaRegistro   = DateTime.SpecifyKind(r.GetDateTime(7), DateTimeKind.Utc),
    };
}
