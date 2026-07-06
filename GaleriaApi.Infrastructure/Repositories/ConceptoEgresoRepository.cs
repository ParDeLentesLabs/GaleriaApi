using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class ConceptoEgresoRepository : BaseRepository, IConceptoEgresoRepository
{
    public ConceptoEgresoRepository(IConfiguration configuration) : base(configuration) { }

    public async Task<IReadOnlyList<ConceptoEgreso>> ListarPorEmpresaAsync(int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT ConceptoEgresoId, EmpresaId, Codigo, Cuenta, Descripcion, Grupo, Tc, Activo, FechaCreacion
            FROM dbo.ConceptoEgreso
            WHERE EmpresaId = @EmpresaId
            ORDER BY Tc, Cuenta, Codigo;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var list = new List<ConceptoEgreso>();
        while (await reader.ReadAsync(ct))
            list.Add(Map(reader));
        return list;
    }

    public async Task<int> CrearAsync(ConceptoEgreso entity, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO dbo.ConceptoEgreso (EmpresaId, Codigo, Cuenta, Descripcion, Grupo, Tc, Activo)
            VALUES (@EmpresaId, @Codigo, @Cuenta, @Descripcion, @Grupo, @Tc, @Activo);
            SELECT CAST(SCOPE_IDENTITY() AS int);
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        AddParams(cmd, entity);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    public async Task<bool> ActualizarAsync(ConceptoEgreso entity, CancellationToken ct = default)
    {
        const string sql = """
            UPDATE dbo.ConceptoEgreso
            SET Codigo = @Codigo, Cuenta = @Cuenta, Descripcion = @Descripcion,
                Grupo = @Grupo, Tc = @Tc, Activo = @Activo
            WHERE ConceptoEgresoId = @ConceptoEgresoId AND EmpresaId = @EmpresaId;
            SELECT @@ROWCOUNT;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@ConceptoEgresoId", entity.ConceptoEgresoId);
        AddParams(cmd, entity);
        return (int)(await cmd.ExecuteScalarAsync(ct))! > 0;
    }

    public async Task<bool> EliminarAsync(int conceptoEgresoId, int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            DELETE FROM dbo.ConceptoEgreso
            WHERE ConceptoEgresoId = @ConceptoEgresoId AND EmpresaId = @EmpresaId;
            SELECT @@ROWCOUNT;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@ConceptoEgresoId", conceptoEgresoId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        return (int)(await cmd.ExecuteScalarAsync(ct))! > 0;
    }

    private static void AddParams(SqlCommand cmd, ConceptoEgreso e)
    {
        cmd.Parameters.AddWithValue("@EmpresaId",   e.EmpresaId);
        cmd.Parameters.AddWithValue("@Codigo",      e.Codigo);
        cmd.Parameters.AddWithValue("@Cuenta",      e.Cuenta);
        cmd.Parameters.AddWithValue("@Descripcion", e.Descripcion);
        cmd.Parameters.AddWithValue("@Grupo",       e.Grupo);
        cmd.Parameters.AddWithValue("@Tc",          e.Tc);
        cmd.Parameters.AddWithValue("@Activo",      e.Activo);
    }

    private static ConceptoEgreso Map(SqlDataReader r) => new()
    {
        ConceptoEgresoId = r.GetInt32(r.GetOrdinal("ConceptoEgresoId")),
        EmpresaId        = r.GetInt32(r.GetOrdinal("EmpresaId")),
        Codigo           = r.GetString(r.GetOrdinal("Codigo")),
        Cuenta           = r.GetString(r.GetOrdinal("Cuenta")),
        Descripcion      = r.GetString(r.GetOrdinal("Descripcion")),
        Grupo            = r.GetString(r.GetOrdinal("Grupo")),
        Tc               = r.GetString(r.GetOrdinal("Tc")),
        Activo           = r.GetBoolean(r.GetOrdinal("Activo")),
        FechaCreacion    = r.GetDateTime(r.GetOrdinal("FechaCreacion")),
    };
}
