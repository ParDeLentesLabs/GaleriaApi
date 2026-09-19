using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class TipoCambioRepository : BaseRepository, ITipoCambioRepository
{
    public TipoCambioRepository(IConfiguration configuration) : base(configuration) { }

    public async Task<TipoCambioSunat?> ObtenerPorFechaAsync(DateOnly fecha, CancellationToken ct = default)
    {
        const string sql = """
            SELECT TipoCambioId, Fecha, Compra, Venta, Moneda, Fuente, FechaRegistro
            FROM dbo.TipoCambioSunat
            WHERE Fecha = @Fecha;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@Fecha", fecha.ToDateTime(TimeOnly.MinValue));
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Map(reader) : null;
    }

    /// <summary>
    /// Ultimo tipo de cambio publicado en o antes de la fecha. SUNAT no publica los fines de
    /// semana ni feriados: en esos dias rige el ultimo tipo de cambio disponible.
    /// </summary>
    public async Task<TipoCambioSunat?> ObtenerUltimoHastaAsync(DateOnly fecha, CancellationToken ct = default)
    {
        const string sql = """
            SELECT TOP 1 TipoCambioId, Fecha, Compra, Venta, Moneda, Fuente, FechaRegistro
            FROM dbo.TipoCambioSunat
            WHERE Fecha <= @Fecha
            ORDER BY Fecha DESC;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@Fecha", fecha.ToDateTime(TimeOnly.MinValue));
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Map(reader) : null;
    }

    public async Task<bool> ExistePorFechaAsync(DateOnly fecha, CancellationToken ct = default)
    {
        const string sql = "SELECT COUNT(1) FROM dbo.TipoCambioSunat WHERE Fecha = @Fecha;";
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@Fecha", fecha.ToDateTime(TimeOnly.MinValue));
        var count = (int)(await cmd.ExecuteScalarAsync(ct))!;
        return count > 0;
    }

    public async Task<int> InsertarAsync(TipoCambioSunat entity, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO dbo.TipoCambioSunat (Fecha, Compra, Venta, Moneda, Fuente, FechaRegistro)
            VALUES (@Fecha, @Compra, @Venta, @Moneda, @Fuente, @FechaRegistro);
            SELECT CAST(SCOPE_IDENTITY() AS int);
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@Fecha", entity.Fecha.ToDateTime(TimeOnly.MinValue));
        cmd.Parameters.AddWithValue("@Compra", entity.Compra);
        cmd.Parameters.AddWithValue("@Venta", entity.Venta);
        cmd.Parameters.AddWithValue("@Moneda", entity.Moneda);
        cmd.Parameters.AddWithValue("@Fuente", entity.Fuente);
        cmd.Parameters.AddWithValue("@FechaRegistro", entity.FechaRegistro);

        try
        {
            var result = await cmd.ExecuteScalarAsync(ct);
            return Convert.ToInt32(result);
        }
        catch (SqlException ex) when (ex.Number == 2627 || ex.Number == 2601)
        {
            // Duplicado por request concurrente — el dato ya está en BD, no es error
            return 0;
        }
    }

    /// <summary>
    /// Alta o corrección a mano, como el «Tipo de Cambio» de FoxPro: si la fecha ya tiene un
    /// tipo de cambio se reemplaza (por ejemplo cuando SUNAT publica tarde o se cargó mal).
    /// </summary>
    public async Task<int> GuardarAsync(TipoCambioSunat entity, CancellationToken ct = default)
    {
        const string sql = """
            MERGE dbo.TipoCambioSunat WITH (HOLDLOCK) AS t
            USING (SELECT @Fecha AS Fecha) AS s ON t.Fecha = s.Fecha
            WHEN MATCHED THEN UPDATE SET Compra = @Compra, Venta = @Venta, Moneda = @Moneda,
                                         Fuente = @Fuente, FechaRegistro = @FechaRegistro
            WHEN NOT MATCHED THEN
                INSERT (Fecha, Compra, Venta, Moneda, Fuente, FechaRegistro)
                VALUES (@Fecha, @Compra, @Venta, @Moneda, @Fuente, @FechaRegistro);

            SELECT TipoCambioId FROM dbo.TipoCambioSunat WHERE Fecha = @Fecha;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@Fecha", entity.Fecha.ToDateTime(TimeOnly.MinValue));
        cmd.Parameters.AddWithValue("@Compra", entity.Compra);
        cmd.Parameters.AddWithValue("@Venta", entity.Venta);
        cmd.Parameters.AddWithValue("@Moneda", entity.Moneda);
        cmd.Parameters.AddWithValue("@Fuente", entity.Fuente);
        cmd.Parameters.AddWithValue("@FechaRegistro", entity.FechaRegistro);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    public async Task<bool> EliminarAsync(DateOnly fecha, CancellationToken ct = default)
    {
        const string sql = "DELETE FROM dbo.TipoCambioSunat WHERE Fecha = @Fecha;";
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@Fecha", fecha.ToDateTime(TimeOnly.MinValue));
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }

    public async Task<(IReadOnlyList<TipoCambioSunat> Items, int Total)> ListarPagedAsync(
        int pagina, int porPagina,
        int? anio, int? mes,
        DateOnly? fechaDesde, DateOnly? fechaHasta,
        CancellationToken ct = default)
    {
        var where = BuildWhereClause(anio, mes, fechaDesde, fechaHasta);
        var offset = (pagina - 1) * porPagina;

        var sqlData = $"""
            SELECT TipoCambioId, Fecha, Compra, Venta, Moneda, Fuente, FechaRegistro
            FROM dbo.TipoCambioSunat
            {where}
            ORDER BY Fecha DESC
            OFFSET @Offset ROWS FETCH NEXT @PorPagina ROWS ONLY;
            """;

        var sqlCount = $"SELECT COUNT(1) FROM dbo.TipoCambioSunat {where};";

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);

        // Contar total
        int total;
        await using (var cmdCount = new SqlCommand(sqlCount, conn))
        {
            AddFilterParams(cmdCount, anio, mes, fechaDesde, fechaHasta);
            total = (int)(await cmdCount.ExecuteScalarAsync(ct))!;
        }

        // Obtener página
        var items = new List<TipoCambioSunat>();
        await using (var cmdData = new SqlCommand(sqlData, conn))
        {
            AddFilterParams(cmdData, anio, mes, fechaDesde, fechaHasta);
            cmdData.Parameters.AddWithValue("@Offset", offset);
            cmdData.Parameters.AddWithValue("@PorPagina", porPagina);
            await using var reader = await cmdData.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                items.Add(Map(reader));
        }

        return (items, total);
    }

    private static string BuildWhereClause(int? anio, int? mes, DateOnly? desde, DateOnly? hasta)
    {
        var conditions = new List<string>();
        if (anio.HasValue)   conditions.Add("YEAR(Fecha) = @Anio");
        if (mes.HasValue)    conditions.Add("MONTH(Fecha) = @Mes");
        if (desde.HasValue)  conditions.Add("Fecha >= @Desde");
        if (hasta.HasValue)  conditions.Add("Fecha <= @Hasta");
        return conditions.Count > 0 ? "WHERE " + string.Join(" AND ", conditions) : string.Empty;
    }

    private static void AddFilterParams(SqlCommand cmd, int? anio, int? mes, DateOnly? desde, DateOnly? hasta)
    {
        if (anio.HasValue)  cmd.Parameters.AddWithValue("@Anio", anio.Value);
        if (mes.HasValue)   cmd.Parameters.AddWithValue("@Mes", mes.Value);
        if (desde.HasValue) cmd.Parameters.AddWithValue("@Desde", desde.Value.ToDateTime(TimeOnly.MinValue));
        if (hasta.HasValue) cmd.Parameters.AddWithValue("@Hasta", hasta.Value.ToDateTime(TimeOnly.MinValue));
    }

    private static TipoCambioSunat Map(SqlDataReader r) => new()
    {
        TipoCambioId = r.GetInt32(r.GetOrdinal("TipoCambioId")),
        Fecha = DateOnly.FromDateTime(r.GetDateTime(r.GetOrdinal("Fecha"))),
        Compra = r.GetDecimal(r.GetOrdinal("Compra")),
        Venta = r.GetDecimal(r.GetOrdinal("Venta")),
        Moneda = r.GetString(r.GetOrdinal("Moneda")),
        Fuente = r.GetString(r.GetOrdinal("Fuente")),
        FechaRegistro = r.GetDateTime(r.GetOrdinal("FechaRegistro")),
    };
}
