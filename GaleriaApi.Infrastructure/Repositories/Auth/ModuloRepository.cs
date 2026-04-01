using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System.Data;

namespace GaleriaApi.Infrastructure.Repositories.Auth;

public sealed class ModuloRepository : BaseRepository, IModuloRepository
{
    public ModuloRepository(IConfiguration configuration) : base(configuration)
    {
    }

    public async Task<List<Modulo>> ListarCatalogoAsync()
    {
        var modulos = new List<Modulo>();

        using var connection = CreateConnection();
        using var command = new SqlCommand(
            @"SELECT
                ModuloId,
                Nombre,
                ParentModuloId,
                Url,
                Icono,
                Orden,
                IsClickable,
                Habilitado
              FROM dbo.Modulos
              WHERE Habilitado = 1
              ORDER BY ISNULL(Orden, 0), Nombre;",
            connection)
        {
            CommandType = CommandType.Text
        };

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            modulos.Add(MapModuloFromReader(reader));
        }

        return modulos;
    }

    public async Task<List<Modulo>> ListarPorRoleAsync(int roleId)
    {
        var modulos = new List<Modulo>();

        using var connection = CreateConnection();
        using var command = CreateCommand(connection, "dbo.sp_Modulos_ListarPorRole");
        AddParameter(command, "@RoleId", roleId);

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            modulos.Add(MapModuloFromReader(reader));
        }

        return modulos;
    }

    public async Task<List<Modulo>> ListarPorUsuarioAsync(int usuarioId)
    {
        var modulos = new List<Modulo>();

        using var connection = CreateConnection();
        using var command = CreateCommand(connection, "dbo.sp_Modulos_ListarPorUsuario");
        AddParameter(command, "@UsuarioId", usuarioId);

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            modulos.Add(MapModuloFromReader(reader));
        }

        return modulos;
    }

    public async Task<List<int>> ListarModuloIdsPorRolAsync(int roleId)
    {
        var moduloIds = new List<int>();

        using var connection = CreateConnection();
        using var command = new SqlCommand(
            @"SELECT DISTINCT p.ModuloId
              FROM dbo.RolPermisos rp
              INNER JOIN dbo.Permisos p ON p.PermisoId = rp.PermisoId
              WHERE rp.RolId = @RoleId
                AND p.ModuloId IS NOT NULL
                AND ISNULL(p.Habilitado, 1) = 1;",
            connection)
        {
            CommandType = CommandType.Text
        };

        command.Parameters.AddWithValue("@RoleId", roleId);

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            moduloIds.Add(reader.GetInt32(0));
        }

        return moduloIds;
    }

    public async Task ReemplazarModulosPorRolAsync(int roleId, IReadOnlyCollection<int> moduloIds)
    {
        using var connection = CreateConnection();
        await connection.OpenAsync();

        using var transaction = await connection.BeginTransactionAsync();

        try
        {
            using (var deleteCommand = new SqlCommand(
                @"DELETE rp
                  FROM dbo.RolPermisos rp
                  INNER JOIN dbo.Permisos p ON p.PermisoId = rp.PermisoId
                  WHERE rp.RolId = @RoleId
                    AND p.ModuloId IS NOT NULL;",
                connection,
                (SqlTransaction)transaction))
            {
                deleteCommand.Parameters.AddWithValue("@RoleId", roleId);
                await deleteCommand.ExecuteNonQueryAsync();
            }

            foreach (var moduloId in moduloIds.Distinct().Where(x => x > 0))
            {
                using var insertCommand = new SqlCommand(
                    @"INSERT INTO dbo.RolPermisos (RolId, PermisoId, FechaAsignado)
                      SELECT @RoleId, p.PermisoId, SYSUTCDATETIME()
                      FROM dbo.Permisos p
                      WHERE p.ModuloId = @ModuloId
                        AND ISNULL(p.Habilitado, 1) = 1
                        AND NOT EXISTS (
                            SELECT 1
                            FROM dbo.RolPermisos rp
                            WHERE rp.RolId = @RoleId
                              AND rp.PermisoId = p.PermisoId
                        );",
                    connection,
                    (SqlTransaction)transaction);

                insertCommand.Parameters.AddWithValue("@RoleId", roleId);
                insertCommand.Parameters.AddWithValue("@ModuloId", moduloId);
                await insertCommand.ExecuteNonQueryAsync();
            }

            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    private static Modulo MapModuloFromReader(SqlDataReader reader)
    {
        var hasIsClickable = HasColumn(reader, "IsClickable");

        return new Modulo
        {
            ModuloId = reader.GetInt32(reader.GetOrdinal("ModuloId")),
            Nombre = reader.GetString(reader.GetOrdinal("Nombre")),
            ParentModuloId = reader.IsDBNull(reader.GetOrdinal("ParentModuloId")) ? null : reader.GetInt32(reader.GetOrdinal("ParentModuloId")),
            Url = reader.IsDBNull(reader.GetOrdinal("Url")) ? null : reader.GetString(reader.GetOrdinal("Url")),
            Icono = reader.IsDBNull(reader.GetOrdinal("Icono")) ? null : reader.GetString(reader.GetOrdinal("Icono")),
            Orden = reader.IsDBNull(reader.GetOrdinal("Orden")) ? 0 : reader.GetInt32(reader.GetOrdinal("Orden")),
            IsClickable = hasIsClickable && !reader.IsDBNull(reader.GetOrdinal("IsClickable")) && reader.GetBoolean(reader.GetOrdinal("IsClickable")),
            Habilitado = reader.GetBoolean(reader.GetOrdinal("Habilitado"))
        };
    }

    private static bool HasColumn(SqlDataReader reader, string columnName)
    {
        for (var i = 0; i < reader.FieldCount; i++)
        {
            if (reader.GetName(i).Equals(columnName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
