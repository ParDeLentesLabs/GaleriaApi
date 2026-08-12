using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class DescuentoRepository : BaseRepository, IDescuentoRepository
{
    public DescuentoRepository(IConfiguration configuration) : base(configuration) { }

    public async Task<IReadOnlyList<Descuento>> ListarPorEmpresaAsync(int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT DescuentoId, EmpresaId, Tienda, Reg, Inquilino, FechaInicio,
                   DescuentoMant, DescuentoArb, PagoMensual, TotalMensual, Activo
            FROM dbo.Descuento
            WHERE EmpresaId = @EmpresaId
            ORDER BY Tienda;
            """;

        var list = new List<Descuento>();
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(MapRow(r));
        return list;
    }

    public async Task<Descuento?> ObtenerPorIdAsync(int id, int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT DescuentoId, EmpresaId, Tienda, Reg, Inquilino, FechaInicio,
                   DescuentoMant, DescuentoArb, PagoMensual, TotalMensual, Activo
            FROM dbo.Descuento
            WHERE DescuentoId = @Id AND EmpresaId = @EmpresaId;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@Id",         id);
        cmd.Parameters.AddWithValue("@EmpresaId",  empresaId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? MapRow(r) : null;
    }

    public async Task<int> CrearAsync(Descuento d, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO dbo.Descuento
                (EmpresaId, Tienda, Reg, Inquilino, FechaInicio, DescuentoMant, DescuentoArb, PagoMensual, TotalMensual, Activo)
            OUTPUT INSERTED.DescuentoId
            VALUES (@EmpresaId, @Tienda, @Reg, @Inquilino, @FechaInicio, @DescuentoMant, @DescuentoArb, @PagoMensual, @TotalMensual, @Activo);
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = BuildCmd(sql, conn, d);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    public async Task ActualizarAsync(Descuento d, CancellationToken ct = default)
    {
        const string sql = """
            UPDATE dbo.Descuento SET
                Tienda = @Tienda, Reg = @Reg, Inquilino = @Inquilino,
                FechaInicio = @FechaInicio, DescuentoMant = @DescuentoMant,
                DescuentoArb = @DescuentoArb, PagoMensual = @PagoMensual,
                TotalMensual = @TotalMensual, Activo = @Activo,
                FechaModificacion = GETDATE()
            WHERE DescuentoId = @Id AND EmpresaId = @EmpresaId;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = BuildCmd(sql, conn, d);
        cmd.Parameters.AddWithValue("@Id", d.DescuentoId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task EliminarAsync(int id, int empresaId, CancellationToken ct = default)
    {
        const string sql = "DELETE FROM dbo.Descuento WHERE DescuentoId = @Id AND EmpresaId = @EmpresaId;";
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@Id",        id);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<DescuentoProRataFila>> CalcularProRataAsync(
        int empresaId, int mes, int anno, CancellationToken ct = default)
    {
        const string sql = """
            WITH padron_medio AS (
                SELECT Puesto, Reg, Nombre, FechaInicio
                FROM dbo.PadronActivo
                WHERE EmpresaId = @EmpresaId
                  AND FechaInicio IS NOT NULL
                  AND MONTH(FechaInicio) = @Mes
                  AND YEAR(FechaInicio)  = @Anno
                  AND DAY(FechaInicio)   > 1
                  AND ISNULL(Activo, '') <> 'N'
            ),
            cargos AS (
                SELECT
                    Reg,
                    SUM(CASE WHEN LTRIM(RTRIM(CConcepto)) = 'E006' THEN ISNULL(MontoD, 0) ELSE 0 END) AS MontoMant,
                    SUM(CASE WHEN LTRIM(RTRIM(CConcepto)) = 'E003' THEN ISNULL(MontoD, 0) ELSE 0 END) AS MontoArb
                FROM dbo.CtaCte
                WHERE EmpresaId = @EmpresaId
                  AND TRY_CAST(LTRIM(RTRIM(Mes)) AS INT) = @Mes
                  AND Anno = @Anno
                  AND UPPER(LTRIM(RTRIM(Grupo))) = 'MANTENIMIENTO'
                  AND LTRIM(RTRIM(CConcepto)) IN ('E003', 'E006')
                GROUP BY Reg
            )
            SELECT p.Puesto, p.Reg, p.Nombre, p.FechaInicio,
                   ISNULL(c.MontoMant, 0) AS MontoMant,
                   ISNULL(c.MontoArb,  0) AS MontoArb
            FROM padron_medio p
            LEFT JOIN cargos c ON c.Reg = p.Reg
            ORDER BY p.Puesto;
            """;

        var list = new List<DescuentoProRataFila>();
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 30 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Mes",        mes);
        cmd.Parameters.AddWithValue("@Anno",       anno);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new DescuentoProRataFila
            {
                Tienda      = r.GetString(0),
                Reg         = r.IsDBNull(1) ? null : r.GetInt32(1),
                Inquilino   = r.IsDBNull(2) ? null : r.GetString(2),
                FechaInicio = r.GetDateTime(3),
                MontoMant   = r.GetDecimal(4),
                MontoArb    = r.GetDecimal(5),
            });
        }
        return list;
    }

    public async Task<int> GrabarLoteProRataAsync(
        int empresaId, IReadOnlyList<Descuento> filas, CancellationToken ct = default)
    {
        if (filas.Count == 0) return 0;

        const string merge = """
            MERGE dbo.Descuento AS t
            USING (SELECT @EmpresaId, @Tienda, @Reg, @Inquilino, @FechaInicio,
                          @DescuentoMant, @DescuentoArb, @Total, @PagoMensual, @TotalMensual)
              AS s(EmpresaId, Tienda, Reg, Inquilino, FechaInicio,
                   DescuentoMant, DescuentoArb, Total, PagoMensual, TotalMensual)
            ON t.EmpresaId = s.EmpresaId AND t.Reg = s.Reg
            WHEN MATCHED THEN
                UPDATE SET Tienda=s.Tienda, Inquilino=s.Inquilino, FechaInicio=s.FechaInicio,
                           DescuentoMant=s.DescuentoMant, DescuentoArb=s.DescuentoArb, Total=s.Total,
                           PagoMensual=s.PagoMensual, TotalMensual=s.TotalMensual, Activo=1,
                           FechaModificacion=GETDATE()
            WHEN NOT MATCHED THEN
                INSERT (EmpresaId, Tienda, Reg, Inquilino, FechaInicio, DescuentoMant, DescuentoArb, Total, PagoMensual, TotalMensual, Activo, FechaCreacion)
                VALUES (s.EmpresaId, s.Tienda, s.Reg, s.Inquilino, s.FechaInicio, s.DescuentoMant, s.DescuentoArb, s.Total, s.PagoMensual, s.TotalMensual, 1, GETDATE());
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);

        try
        {
            int afectados = 0;
            foreach (var d in filas)
            {
                await using var cmd = new SqlCommand(merge, conn, tx) { CommandTimeout = 30 };
                cmd.Parameters.AddWithValue("@EmpresaId",    empresaId);
                cmd.Parameters.AddWithValue("@Tienda",       d.Tienda);
                cmd.Parameters.AddWithValue("@Reg",          d.Reg.HasValue ? (object)d.Reg.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("@Inquilino",    string.IsNullOrEmpty(d.Inquilino) ? DBNull.Value : d.Inquilino);
                cmd.Parameters.AddWithValue("@FechaInicio",  d.FechaInicio.HasValue ? (object)d.FechaInicio.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("@DescuentoMant", d.DescuentoMant);
                cmd.Parameters.AddWithValue("@DescuentoArb",  d.DescuentoArb);
                cmd.Parameters.AddWithValue("@Total",        d.DescuentoMant + d.DescuentoArb);
                cmd.Parameters.AddWithValue("@PagoMensual",  d.PagoMensual.HasValue  ? (object)d.PagoMensual.Value  : DBNull.Value);
                cmd.Parameters.AddWithValue("@TotalMensual", d.TotalMensual.HasValue ? (object)d.TotalMensual.Value : DBNull.Value);
                afectados += await cmd.ExecuteNonQueryAsync(ct);
            }
            await tx.CommitAsync(ct);
            return afectados;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private static Descuento MapRow(SqlDataReader r) => new()
    {
        DescuentoId   = r.GetInt32(0),
        EmpresaId     = r.GetInt32(1),
        Tienda        = r.GetString(2),
        Reg           = r.IsDBNull(3)  ? null : r.GetInt32(3),
        Inquilino     = r.IsDBNull(4)  ? null : r.GetString(4),
        FechaInicio   = r.IsDBNull(5)  ? null : r.GetDateTime(5),
        DescuentoMant = r.GetDecimal(6),
        DescuentoArb  = r.GetDecimal(7),
        PagoMensual   = r.IsDBNull(8)  ? null : r.GetDecimal(8),
        TotalMensual  = r.IsDBNull(9)  ? null : r.GetDecimal(9),
        Activo        = r.GetBoolean(10),
    };

    private static SqlCommand BuildCmd(string sql, SqlConnection conn, Descuento d)
    {
        var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId",    d.EmpresaId);
        cmd.Parameters.AddWithValue("@Tienda",       d.Tienda);
        cmd.Parameters.AddWithValue("@Reg",          d.Reg.HasValue ? (object)d.Reg.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@Inquilino",    string.IsNullOrEmpty(d.Inquilino) ? DBNull.Value : d.Inquilino);
        cmd.Parameters.AddWithValue("@FechaInicio",  d.FechaInicio.HasValue ? (object)d.FechaInicio.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@DescuentoMant", d.DescuentoMant);
        cmd.Parameters.AddWithValue("@DescuentoArb",  d.DescuentoArb);
        cmd.Parameters.AddWithValue("@PagoMensual",  d.PagoMensual.HasValue ? (object)d.PagoMensual.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@TotalMensual", d.TotalMensual.HasValue ? (object)d.TotalMensual.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@Activo",       d.Activo);
        return cmd;
    }
}
