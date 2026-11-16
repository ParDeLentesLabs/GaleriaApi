using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System.Data;

namespace GaleriaApi.Infrastructure.Repositories.Auth;

public sealed class EmpresaRepository : BaseRepository, IEmpresaRepository, IGaleriaDatosRepository
{
    public async Task<bool> ActualizarContactoAsync(int empresaId, string direccion, string? telefono)
    {
        using var connection = CreateConnection();
        using var command = new SqlCommand(
            @"UPDATE dbo.Empresa
                 SET Direccion = @Direccion, Telefono = @Telefono, FechaModificacion = SYSUTCDATETIME()
               WHERE EmpresaId = @EmpresaId AND Activo = 1;",
            connection);
        command.Parameters.Add("@EmpresaId", SqlDbType.Int).Value = empresaId;
        command.Parameters.Add("@Direccion", SqlDbType.NVarChar, 1000).Value = direccion;
        command.Parameters.Add("@Telefono", SqlDbType.NVarChar, 100).Value = (object?)telefono ?? DBNull.Value;

        await connection.OpenAsync();
        return await command.ExecuteNonQueryAsync() == 1;
    }

    public async Task<bool> ActualizarLogoAsync(int empresaId, string? logo)
    {
        using var connection = CreateConnection();
        using var command = new SqlCommand(
            @"UPDATE dbo.Empresa
                 SET Logo = @Logo, FechaModificacion = SYSUTCDATETIME()
               WHERE EmpresaId = @EmpresaId AND Activo = 1;",
            connection);
        command.Parameters.Add("@EmpresaId", SqlDbType.Int).Value = empresaId;
        command.Parameters.Add("@Logo", SqlDbType.NVarChar, 1024).Value = (object?)logo ?? DBNull.Value;

        await connection.OpenAsync();
        return await command.ExecuteNonQueryAsync() == 1;
    }

    public async Task<bool> GuardarOrdenAsync(IReadOnlyList<int> empresaIdsEnOrden)
    {
        using var connection = CreateConnection();
        await connection.OpenAsync();
        await EsquemaFase2.AsegurarAsync(connection, CancellationToken.None);

        if (empresaIdsEnOrden.Count == 0) return false;

        // Una sola sentencia, todo o nada. El candado pone en fila los guardados que llegan a la vez (si no, SQL Server
        // bloquea las filas en distinto orden en cada uno y se traban): cada uno espera al anterior y queda el último.
        var filas = string.Join(", ", empresaIdsEnOrden.Select((_, i) => $"(@Id{i}, {i + 1})"));
        using var tx = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            using var command = new SqlCommand(
                $@"SET NOCOUNT ON;
                   DECLARE @candado int;
                   EXEC @candado = sp_getapplock @Resource = N'Galerias.Orden', @LockMode = N'Exclusive',
                                                 @LockOwner = N'Transaction', @LockTimeout = 15000;
                   IF @candado < 0 THROW 50001, N'No se pudo guardar el orden de las galerías: otro guardado tardó demasiado.', 1;
                   UPDATE e SET Orden = v.Orden
                     FROM dbo.Empresa e
                     JOIN (VALUES {filas}) AS v (EmpresaId, Orden) ON v.EmpresaId = e.EmpresaId
                    WHERE e.Activo = 1;
                   SELECT @@ROWCOUNT;", connection, tx);
            for (var i = 0; i < empresaIdsEnOrden.Count; i++)
                command.Parameters.Add($"@Id{i}", SqlDbType.Int).Value = empresaIdsEnOrden[i];

            if (Convert.ToInt32(await command.ExecuteScalarAsync()) != empresaIdsEnOrden.Count)
            {
                await tx.RollbackAsync();
                return false;
            }

            await tx.CommitAsync();
            return true;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public EmpresaRepository(IConfiguration configuration) : base(configuration)
    {
    }

    // Las listas de galerías salen en el orden que fijó el SuperAdmin (Accesos → Galerías). Una galería sin orden (recién
    // creada en la base) va al final, por nombre, como salían antes con sp_Empresa_ListarActivas / sp_Empresa_ListarPorUsuario.
    private const string ColumnasEmpresa = @"
        e.EmpresaId, e.RazonSocial, e.NombreComercial, e.Ruc, e.Direccion, e.Telefono, e.Email, e.Logo, e.Activo,
        e.FechaCreacion, e.FechaModificacion, e.Orden";

    private const string OrdenEmpresas = @"
        ORDER BY CASE WHEN e.Orden IS NULL THEN 1 ELSE 0 END, e.Orden, e.NombreComercial, e.RazonSocial, e.EmpresaId;";

    public async Task<List<Empresa>> ListarActivasAsync()
    {
        using var connection = CreateConnection();
        await connection.OpenAsync();
        await EsquemaFase2.AsegurarAsync(connection, CancellationToken.None);

        using var command = new SqlCommand(
            $"SELECT {ColumnasEmpresa} FROM dbo.Empresa e WHERE e.Activo = 1 {OrdenEmpresas}", connection);
        return await LeerEmpresasAsync(command);
    }

    public async Task<List<Empresa>> ListarPorUsuarioAsync(int usuarioId)
    {
        using var connection = CreateConnection();
        await connection.OpenAsync();
        await EsquemaFase2.AsegurarAsync(connection, CancellationToken.None);

        // Las mismas reglas de sp_Empresa_ListarPorUsuario: la galería activa que tiene asignada (UsuarioEmpresa activo) o
        // la de su cuenta (Usuario.EmpresaId).
        using var command = new SqlCommand(
            $@"SELECT {ColumnasEmpresa}
                 FROM dbo.Empresa e
                WHERE e.Activo = 1
                  AND (EXISTS (SELECT 1 FROM dbo.UsuarioEmpresa ue
                                WHERE ue.UsuarioId = @UsuarioId AND ue.EmpresaId = e.EmpresaId AND ue.Activo = 1)
                       OR EXISTS (SELECT 1 FROM dbo.Usuario u
                                   WHERE u.UsuarioId = @UsuarioId AND u.EmpresaId = e.EmpresaId))
                {OrdenEmpresas}", connection);
        command.Parameters.Add("@UsuarioId", SqlDbType.Int).Value = usuarioId;
        return await LeerEmpresasAsync(command);
    }

    private static async Task<List<Empresa>> LeerEmpresasAsync(SqlCommand command)
    {
        var empresas = new List<Empresa>();
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            empresas.Add(MapEmpresaFromReader(reader));
        }
        return empresas;
    }

    public async Task<Empresa?> ObtenerPorIdAsync(int empresaId)
    {
        using var connection = CreateConnection();
        using var command = CreateCommand(connection, "dbo.sp_Empresa_ObtenerPorId");

        AddParameter(command, "@EmpresaId", empresaId);

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();

        if (await reader.ReadAsync())
        {
            return MapEmpresaFromReader(reader);
        }

        return null;
    }

    public async Task<bool> UsuarioTieneAccesoAsync(int usuarioId, int empresaId)
    {
        using var connection = CreateConnection();
        using var command = CreateCommand(connection, "dbo.sp_Usuario_TieneAccesoEmpresa");

        AddParameter(command, "@UsuarioId", usuarioId);
        AddParameter(command, "@EmpresaId", empresaId);

        await connection.OpenAsync();
        var result = await command.ExecuteScalarAsync();

        return result != null && Convert.ToBoolean(result);
    }

    public async Task<bool> AsignarUsuarioAEmpresaAsync(int usuarioId, int empresaId)
    {
        using var connection = CreateConnection();
        using var command = new SqlCommand(
            @"IF EXISTS (
                    SELECT 1 FROM dbo.UsuarioEmpresa
                    WHERE UsuarioId = @UsuarioId AND EmpresaId = @EmpresaId
                )
                BEGIN
                    UPDATE dbo.UsuarioEmpresa
                    SET Activo = 1
                    WHERE UsuarioId = @UsuarioId AND EmpresaId = @EmpresaId;
                END
                ELSE
                BEGIN
                    INSERT INTO dbo.UsuarioEmpresa (UsuarioId, EmpresaId, Activo, FechaCreacion)
                    VALUES (@UsuarioId, @EmpresaId, 1, SYSUTCDATETIME());
                END;",
            connection)
        {
            CommandType = CommandType.Text
        };

        command.Parameters.AddWithValue("@UsuarioId", usuarioId);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);

        await connection.OpenAsync();
        var rows = await command.ExecuteNonQueryAsync();
        return rows > 0;
    }

    public async Task<bool> RevocarUsuarioDeEmpresaAsync(int usuarioId, int empresaId)
    {
        using var connection = CreateConnection();
        using var command = new SqlCommand(
            @"DELETE FROM dbo.UsuarioEmpresa
              WHERE UsuarioId = @UsuarioId
                AND EmpresaId = @EmpresaId;",
            connection)
        {
            CommandType = CommandType.Text
        };

        command.Parameters.AddWithValue("@UsuarioId", usuarioId);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);

        await connection.OpenAsync();
        var rows = await command.ExecuteNonQueryAsync();
        return rows > 0;
    }

    public async Task ReemplazarEmpresasDeUsuarioAsync(int usuarioId, IReadOnlyCollection<int> empresaIds)
    {
        using var connection = CreateConnection();
        await connection.OpenAsync();

        using var tx = await connection.BeginTransactionAsync();

        try
        {
            using (var deleteCommand = new SqlCommand(
                @"DELETE FROM dbo.UsuarioEmpresa WHERE UsuarioId = @UsuarioId;",
                connection,
                (SqlTransaction)tx))
            {
                deleteCommand.Parameters.AddWithValue("@UsuarioId", usuarioId);
                await deleteCommand.ExecuteNonQueryAsync();
            }

            foreach (var empresaId in empresaIds.Distinct())
            {
                using var insertCommand = new SqlCommand(
                    @"INSERT INTO dbo.UsuarioEmpresa (UsuarioId, EmpresaId, Activo, FechaCreacion)
                      VALUES (@UsuarioId, @EmpresaId, 1, SYSUTCDATETIME());",
                    connection,
                    (SqlTransaction)tx);

                insertCommand.Parameters.AddWithValue("@UsuarioId", usuarioId);
                insertCommand.Parameters.AddWithValue("@EmpresaId", empresaId);

                await insertCommand.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    private static Empresa MapEmpresaFromReader(SqlDataReader reader)
    {
        return new Empresa
        {
            EmpresaId = reader.GetInt32(reader.GetOrdinal("EmpresaId")),
            RazonSocial = reader.GetString(reader.GetOrdinal("RazonSocial")),
            NombreComercial = reader.IsDBNull(reader.GetOrdinal("NombreComercial")) ? null : reader.GetString(reader.GetOrdinal("NombreComercial")),
            Ruc = reader.IsDBNull(reader.GetOrdinal("Ruc")) ? null : reader.GetString(reader.GetOrdinal("Ruc")),
            Direccion = reader.IsDBNull(reader.GetOrdinal("Direccion")) ? null : reader.GetString(reader.GetOrdinal("Direccion")),
            Telefono = reader.IsDBNull(reader.GetOrdinal("Telefono")) ? null : reader.GetString(reader.GetOrdinal("Telefono")),
            Email = reader.IsDBNull(reader.GetOrdinal("Email")) ? null : reader.GetString(reader.GetOrdinal("Email")),
            Logo = reader.IsDBNull(reader.GetOrdinal("Logo")) ? null : reader.GetString(reader.GetOrdinal("Logo")),
            Activo = reader.GetBoolean(reader.GetOrdinal("Activo")),
            FechaCreacion = reader.GetDateTime(reader.GetOrdinal("FechaCreacion")),
            FechaModificacion = reader.IsDBNull(reader.GetOrdinal("FechaModificacion")) ? null : reader.GetDateTime(reader.GetOrdinal("FechaModificacion")),
            // sp_Empresa_ObtenerPorId no trae el orden: solo las listas lo usan.
            Orden = TieneColumna(reader, "Orden") && !reader.IsDBNull(reader.GetOrdinal("Orden")) ? reader.GetInt32(reader.GetOrdinal("Orden")) : null
        };
    }

    private static bool TieneColumna(SqlDataReader reader, string nombre)
    {
        for (var i = 0; i < reader.FieldCount; i++)
        {
            if (string.Equals(reader.GetName(i), nombre, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
