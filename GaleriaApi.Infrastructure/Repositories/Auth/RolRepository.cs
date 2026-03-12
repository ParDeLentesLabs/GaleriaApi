using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Extensions.Configuration;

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
            roles.Add(new Rol
            {
                RoleId = reader.GetInt32(reader.GetOrdinal("RolId")),
                Name = reader.GetString(reader.GetOrdinal("Nombre")),
                Description = reader.IsDBNull(reader.GetOrdinal("Descripcion")) ? null : reader.GetString(reader.GetOrdinal("Descripcion"))
            });
        }

        return roles;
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
}
