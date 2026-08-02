using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class TiendaDocumentoRepository : ITiendaDocumentoRepository
{
    private readonly string _connectionString;

    public TiendaDocumentoRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("La cadena de conexion 'DefaultConnection' no esta configurada.");
    }

    public async Task<IReadOnlyList<TiendaDocumento>> ListarPorTiendaAsync(int tiendaId, int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT d.TiendaDocumentoId, d.TiendaId, d.UsuarioId, d.Tipo,
                   d.NombreOriginal, d.NombreArchivo, d.RutaRelativa,
                   d.ContentType, d.TamanioBytes, d.FechaCreacion
            FROM dbo.TiendaDocumento d
            INNER JOIN dbo.Tienda t ON t.TiendaId = d.TiendaId
            WHERE d.TiendaId = @TiendaId AND t.EmpresaId = @EmpresaId
            ORDER BY d.FechaCreacion DESC;
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@TiendaId", tiendaId);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);

        var list = new List<TiendaDocumento>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            list.Add(MapRow(reader));
        return list;
    }

    public async Task<TiendaDocumento?> ObtenerPorIdAsync(int docId, int tiendaId, int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT d.TiendaDocumentoId, d.TiendaId, d.UsuarioId, d.Tipo,
                   d.NombreOriginal, d.NombreArchivo, d.RutaRelativa,
                   d.ContentType, d.TamanioBytes, d.FechaCreacion
            FROM dbo.TiendaDocumento d
            INNER JOIN dbo.Tienda t ON t.TiendaId = d.TiendaId
            WHERE d.TiendaDocumentoId = @DocId AND d.TiendaId = @TiendaId AND t.EmpresaId = @EmpresaId;
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@DocId", docId);
        command.Parameters.AddWithValue("@TiendaId", tiendaId);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);

        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? MapRow(reader) : null;
    }

    public async Task<int> CrearAsync(TiendaDocumento doc, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO dbo.TiendaDocumento
                (TiendaId, UsuarioId, Tipo, NombreOriginal, NombreArchivo, RutaRelativa, ContentType, TamanioBytes, FechaCreacion)
            OUTPUT INSERTED.TiendaDocumentoId
            VALUES
                (@TiendaId, @UsuarioId, @Tipo, @NombreOriginal, @NombreArchivo, @RutaRelativa, @ContentType, @TamanioBytes, @FechaCreacion);
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@TiendaId",       doc.TiendaId);
        command.Parameters.AddWithValue("@UsuarioId",      doc.UsuarioId);
        command.Parameters.AddWithValue("@Tipo",           doc.Tipo);
        command.Parameters.AddWithValue("@NombreOriginal", doc.NombreOriginal);
        command.Parameters.AddWithValue("@NombreArchivo",  doc.NombreArchivo);
        command.Parameters.AddWithValue("@RutaRelativa",   doc.RutaRelativa);
        command.Parameters.AddWithValue("@ContentType",    doc.ContentType);
        command.Parameters.AddWithValue("@TamanioBytes",   doc.TamanioBytes);
        command.Parameters.AddWithValue("@FechaCreacion",  doc.FechaCreacion);

        var result = await command.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result);
    }

    public async Task<bool> EliminarAsync(int docId, int tiendaId, int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            DELETE d
            FROM dbo.TiendaDocumento d
            INNER JOIN dbo.Tienda t ON t.TiendaId = d.TiendaId
            WHERE d.TiendaDocumentoId = @DocId AND d.TiendaId = @TiendaId AND t.EmpresaId = @EmpresaId;
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@DocId",    docId);
        command.Parameters.AddWithValue("@TiendaId", tiendaId);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);

        var rows = await command.ExecuteNonQueryAsync(ct);
        return rows > 0;
    }

    public async Task<int> ContarPorTipoAsync(int tiendaId, string tipo, CancellationToken ct = default)
    {
        const string sql = "SELECT COUNT(1) FROM dbo.TiendaDocumento WHERE TiendaId = @TiendaId AND Tipo = @Tipo;";

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@TiendaId", tiendaId);
        command.Parameters.AddWithValue("@Tipo", tipo);

        var result = await command.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result);
    }

    private static TiendaDocumento MapRow(SqlDataReader r) => new()
    {
        TiendaDocumentoId = r.GetInt32(r.GetOrdinal("TiendaDocumentoId")),
        TiendaId          = r.GetInt32(r.GetOrdinal("TiendaId")),
        UsuarioId         = r.GetInt32(r.GetOrdinal("UsuarioId")),
        Tipo              = r.GetString(r.GetOrdinal("Tipo")),
        NombreOriginal    = r.GetString(r.GetOrdinal("NombreOriginal")),
        NombreArchivo     = r.GetString(r.GetOrdinal("NombreArchivo")),
        RutaRelativa      = r.GetString(r.GetOrdinal("RutaRelativa")),
        ContentType       = r.GetString(r.GetOrdinal("ContentType")),
        TamanioBytes      = r.GetInt64(r.GetOrdinal("TamanioBytes")),
        FechaCreacion     = r.GetDateTime(r.GetOrdinal("FechaCreacion")),
    };
}
