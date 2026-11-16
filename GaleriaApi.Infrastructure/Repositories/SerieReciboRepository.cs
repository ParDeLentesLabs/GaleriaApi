using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class SerieReciboRepository : BaseRepository, ISerieReciboRepository
{
    public SerieReciboRepository(IConfiguration configuration) : base(configuration) { }

    public async Task<IReadOnlyList<SerieRecibo>> ListarPorEmpresaAsync(int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT s.SerieId, s.EmpresaId, s.Codigo, s.Descripcion, s.Prefijo, s.NumeroActual,
                   s.Activa, s.FechaCreacion,
                   -- El correlativo real: el mismo MAX + 1 que aplica la cobranza al grabar.
                   ISNULL((SELECT MAX(TRY_CAST(SUBSTRING(m.Recibo, CHARINDEX('-', m.Recibo) + 1, 10) AS int))
                           FROM dbo.Movimiento m
                           WHERE m.EmpresaId = s.EmpresaId
                             AND m.Recibo LIKE LTRIM(RTRIM(s.Prefijo)) + '-%'), 0) + 1 AS ProximoNumero
            FROM dbo.SeriesRecibo s
            WHERE s.EmpresaId = @EmpresaId
            ORDER BY s.Codigo;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var list = new List<SerieRecibo>();
        while (await reader.ReadAsync(ct))
            list.Add(Map(reader));
        return list;
    }

    public async Task<SerieRecibo?> ObtenerPorCodigoAsync(int empresaId, string codigo, CancellationToken ct = default)
    {
        const string sql = """
            SELECT SerieId, EmpresaId, Codigo, Descripcion, Prefijo, NumeroActual, Activa, FechaCreacion
            FROM dbo.SeriesRecibo
            WHERE EmpresaId = @EmpresaId AND Codigo = @Codigo;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Codigo", codigo);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Map(reader) : null;
    }

    public async Task<int> InsertarAsync(SerieRecibo serie, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO dbo.SeriesRecibo (EmpresaId, Codigo, Descripcion, Prefijo, NumeroActual, Activa)
            VALUES (@EmpresaId, @Codigo, @Descripcion, @Prefijo, @NumeroActual, @Activa);
            SELECT CAST(SCOPE_IDENTITY() AS int);
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", serie.EmpresaId);
        cmd.Parameters.AddWithValue("@Codigo", serie.Codigo);
        cmd.Parameters.AddWithValue("@Descripcion", serie.Descripcion);
        cmd.Parameters.AddWithValue("@Prefijo", serie.Prefijo);
        cmd.Parameters.AddWithValue("@NumeroActual", serie.NumeroActual);
        cmd.Parameters.AddWithValue("@Activa", serie.Activa);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    public async Task<int> ActualizarAsync(SerieRecibo serie, CancellationToken ct = default)
    {
        const string sql = """
            UPDATE dbo.SeriesRecibo
            SET Descripcion = @Descripcion, Prefijo = @Prefijo,
                NumeroActual = @NumeroActual, Activa = @Activa
            WHERE SerieId = @SerieId AND EmpresaId = @EmpresaId;
            SELECT @@ROWCOUNT;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@SerieId", serie.SerieId);
        cmd.Parameters.AddWithValue("@EmpresaId", serie.EmpresaId);
        cmd.Parameters.AddWithValue("@Descripcion", serie.Descripcion);
        cmd.Parameters.AddWithValue("@Prefijo", serie.Prefijo);
        cmd.Parameters.AddWithValue("@NumeroActual", serie.NumeroActual);
        cmd.Parameters.AddWithValue("@Activa", serie.Activa);
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    public async Task<int> EliminarAsync(int serieId, int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            DELETE FROM dbo.SeriesRecibo
            WHERE SerieId = @SerieId AND EmpresaId = @EmpresaId;
            SELECT @@ROWCOUNT;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@SerieId", serieId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    private static SerieRecibo Map(SqlDataReader r) => new()
    {
        SerieId       = r.GetInt32(r.GetOrdinal("SerieId")),
        EmpresaId     = r.GetInt32(r.GetOrdinal("EmpresaId")),
        Codigo        = r.GetString(r.GetOrdinal("Codigo")),
        Descripcion   = r.GetString(r.GetOrdinal("Descripcion")),
        Prefijo       = r.GetString(r.GetOrdinal("Prefijo")),
        NumeroActual  = r.GetInt32(r.GetOrdinal("NumeroActual")),
        Activa        = r.GetBoolean(r.GetOrdinal("Activa")),
        FechaCreacion = r.GetDateTime(r.GetOrdinal("FechaCreacion")),
        ProximoNumero = TieneColumna(r, "ProximoNumero") ? r.GetInt32(r.GetOrdinal("ProximoNumero")) : 0,
    };

    /// <summary>Solo el listado trae el correlativo real; las demás consultas no.</summary>
    private static bool TieneColumna(SqlDataReader r, string nombre)
    {
        for (var i = 0; i < r.FieldCount; i++)
            if (string.Equals(r.GetName(i), nombre, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
