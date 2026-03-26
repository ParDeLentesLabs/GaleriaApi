using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System.Data;

namespace GaleriaApi.Infrastructure.Repositories.Auth;

public sealed class RolRepository : BaseRepository, IRolRepository
{
    public RolRepository(IConfiguration configuration) : base(configuration)
    {
    }

    public async Task<List<Rol>> ListarAsync()
    {
        var roles = new List<Rol>();

        using var connection = CreateConnection();
        using var command = CreateCommand(connection, "dbo.sp_Roles_Listar");

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            var hasIsSystemRole = HasColumn(reader, "IsSystemRole");

            roles.Add(new Rol
            {
                RoleId = reader.GetInt32(reader.GetOrdinal("RolId")),
                Name = reader.GetString(reader.GetOrdinal("Nombre")),
                Description = reader.IsDBNull(reader.GetOrdinal("Descripcion")) ? null : reader.GetString(reader.GetOrdinal("Descripcion")),
                IsSystemRole = hasIsSystemRole && !reader.IsDBNull(reader.GetOrdinal("IsSystemRole")) && reader.GetBoolean(reader.GetOrdinal("IsSystemRole"))
            });
        }

        return roles;
    }

    public async Task<Rol?> ObtenerPorIdAsync(int rolId)
    {
        var roles = await ListarAsync();
        return roles.FirstOrDefault(r => r.RoleId == rolId);
    }

    public async Task<List<Rol>> ListarPorUsuarioAsync(int usuarioId)
    {
        var roles = new List<Rol>();

        using var connection = CreateConnection();
        using var command = CreateCommand(connection, "dbo.sp_UserRoles_ListarPorUsuario");
        AddParameter(command, "@UsuarioId", usuarioId);

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            roles.Add(new Rol
            {
                RoleId = reader.GetInt32(reader.GetOrdinal("RoleId")),
                Name = reader.GetString(reader.GetOrdinal("Name"))
            });
        }

        return roles;
    }

    public async Task AsignarRolAUsuarioAsync(int usuarioId, int rolId)
    {
        using var connection = CreateConnection();
        using var command = CreateCommand(connection, "dbo.sp_UsuarioRoles_Insertar");

        AddParameter(command, "@UsuarioId", usuarioId);
        AddParameter(command, "@RolId", rolId);

        await connection.OpenAsync();
        await command.ExecuteNonQueryAsync();
    }

    public async Task<bool> RevocarRolDeUsuarioAsync(int usuarioId, int rolId)
    {
        using var connection = CreateConnection();
        using var command = new SqlCommand(
            @"DELETE FROM dbo.UsuarioRoles
              WHERE UsuarioId = @UsuarioId
                AND RolId = @RolId;",
            connection)
        {
            CommandType = CommandType.Text
        };

        command.Parameters.AddWithValue("@UsuarioId", usuarioId);
        command.Parameters.AddWithValue("@RolId", rolId);

        await connection.OpenAsync();
        var rows = await command.ExecuteNonQueryAsync();
        return rows > 0;
    }

    private static bool HasColumn(Microsoft.Data.SqlClient.SqlDataReader reader, string columnName)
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
