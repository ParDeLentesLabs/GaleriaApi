using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class ConstanteRepository : BaseRepository, IConstanteRepository
{
    public ConstanteRepository(IConfiguration configuration) : base(configuration) { }

    public async Task<IReadOnlyList<Constante>> ListarPorEmpresaAsync(int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT ConstanteId, EmpresaId, Clave, Valor, Descripcion, Grupo, FechaModificacion
            FROM dbo.Constantes
            WHERE EmpresaId = @EmpresaId
            ORDER BY Grupo, Clave;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var list = new List<Constante>();
        while (await reader.ReadAsync(ct))
            list.Add(Map(reader));
        return list;
    }

    public async Task<Constante?> ObtenerPorClaveAsync(int empresaId, string clave, CancellationToken ct = default)
    {
        const string sql = """
            SELECT ConstanteId, EmpresaId, Clave, Valor, Descripcion, Grupo, FechaModificacion
            FROM dbo.Constantes
            WHERE EmpresaId = @EmpresaId AND Clave = @Clave;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Clave", clave);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Map(reader) : null;
    }

    public async Task<int> ActualizarAsync(int empresaId, string clave, string valor, CancellationToken ct = default)
    {
        const string sql = """
            UPDATE dbo.Constantes
            SET Valor = @Valor, FechaModificacion = GETUTCDATE()
            WHERE EmpresaId = @EmpresaId AND Clave = @Clave;
            SELECT @@ROWCOUNT;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Clave", clave);
        cmd.Parameters.AddWithValue("@Valor", valor);
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    public async Task<int> InsertarAsync(Constante constante, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO dbo.Constantes (EmpresaId, Clave, Valor, Descripcion, Grupo, FechaModificacion)
            VALUES (@EmpresaId, @Clave, @Valor, @Descripcion, @Grupo, GETUTCDATE());
            SELECT CAST(SCOPE_IDENTITY() AS int);
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", constante.EmpresaId);
        cmd.Parameters.AddWithValue("@Clave", constante.Clave);
        cmd.Parameters.AddWithValue("@Valor", constante.Valor);
        cmd.Parameters.AddWithValue("@Descripcion", constante.Descripcion);
        cmd.Parameters.AddWithValue("@Grupo", constante.Grupo);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    public async Task<int> EliminarAsync(int constanteId, int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            DELETE FROM dbo.Constantes
            WHERE ConstanteId = @ConstanteId AND EmpresaId = @EmpresaId;
            SELECT @@ROWCOUNT;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@ConstanteId", constanteId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    private static Constante Map(SqlDataReader r) => new()
    {
        ConstanteId       = r.GetInt32(r.GetOrdinal("ConstanteId")),
        EmpresaId         = r.GetInt32(r.GetOrdinal("EmpresaId")),
        Clave             = r.GetString(r.GetOrdinal("Clave")),
        Valor             = r.GetString(r.GetOrdinal("Valor")),
        Descripcion       = r.GetString(r.GetOrdinal("Descripcion")),
        Grupo             = r.GetString(r.GetOrdinal("Grupo")),
        FechaModificacion = r.GetDateTime(r.GetOrdinal("FechaModificacion")),
    };
}
