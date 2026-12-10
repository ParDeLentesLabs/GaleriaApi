using GaleriaApi.Domain.Services;
using Microsoft.Data.SqlClient;

namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>
/// S-32: la versión de una ficha es su <c>rowversion</c> como número (<c>CONVERT(bigint, RowVersion) AS Version</c> en las
/// lecturas). Al guardar, si la pantalla manda la versión que leyó y la fila ya tiene otra, se lanza
/// <see cref="FichaCambiadaException"/> sin escribir. Sin versión (pedidos viejos, scripts) se guarda como antes.
/// </summary>
internal static class ControlDeVersion
{
    public const string ColumnaLeida = "Version";

    /// <summary>Compara y deja la fila tomada hasta el final de la transacción. Si la fila no existe, no hace nada: lo dice el UPDATE.</summary>
    public static async Task ComprobarAsync(
        SqlConnection conexion, SqlTransaction? tx, string tabla, string columnaId, int id, int empresaId, long? version,
        string ficha, CancellationToken ct)
    {
        if (version is null) return;

        var sql = $"SELECT CONVERT(bigint, RowVersion) FROM dbo.{tabla} WITH (UPDLOCK, ROWLOCK) WHERE {columnaId} = @Id AND EmpresaId = @EmpresaId;";
        await using var cmd = new SqlCommand(sql, conexion, tx);
        cmd.Parameters.AddWithValue("@Id", id);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        var actual = await cmd.ExecuteScalarAsync(ct);
        if (actual is null or DBNull) return;
        if (Convert.ToInt64(actual) != version.Value) throw new FichaCambiadaException(ficha);
    }

    /// <summary>La versión si la consulta la trae; null si no.</summary>
    public static long? Leer(SqlDataReader reader)
    {
        for (var i = 0; i < reader.FieldCount; i++)
        {
            if (string.Equals(reader.GetName(i), ColumnaLeida, StringComparison.OrdinalIgnoreCase))
                return reader.IsDBNull(i) ? null : reader.GetInt64(i);
        }
        return null;
    }
}
