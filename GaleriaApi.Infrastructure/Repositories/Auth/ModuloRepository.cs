using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories.Auth;

public sealed class ModuloRepository : BaseRepository, IModuloRepository
{
    public ModuloRepository(IConfiguration configuration) : base(configuration)
    {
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
            modulos.Add(new Modulo
            {
                ModuloId = reader.GetInt32(reader.GetOrdinal("ModuloId")),
                Nombre = reader.GetString(reader.GetOrdinal("Nombre")),
                ParentModuloId = reader.IsDBNull(reader.GetOrdinal("ParentModuloId")) ? null : reader.GetInt32(reader.GetOrdinal("ParentModuloId")),
                Url = reader.IsDBNull(reader.GetOrdinal("Url")) ? null : reader.GetString(reader.GetOrdinal("Url")),
                Icono = reader.IsDBNull(reader.GetOrdinal("Icono")) ? null : reader.GetString(reader.GetOrdinal("Icono")),
                Orden = reader.IsDBNull(reader.GetOrdinal("Orden")) ? null : reader.GetInt32(reader.GetOrdinal("Orden")),
                Habilitado = reader.GetBoolean(reader.GetOrdinal("Habilitado"))
            });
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
            modulos.Add(new Modulo
            {
                ModuloId = reader.GetInt32(reader.GetOrdinal("ModuloId")),
                Nombre = reader.GetString(reader.GetOrdinal("Nombre")),
                ParentModuloId = reader.IsDBNull(reader.GetOrdinal("ParentModuloId")) ? null : reader.GetInt32(reader.GetOrdinal("ParentModuloId")),
                Url = reader.IsDBNull(reader.GetOrdinal("Url")) ? null : reader.GetString(reader.GetOrdinal("Url")),
                Icono = reader.IsDBNull(reader.GetOrdinal("Icono")) ? null : reader.GetString(reader.GetOrdinal("Icono")),
                Orden = reader.IsDBNull(reader.GetOrdinal("Orden")) ? 0 : reader.GetInt32(reader.GetOrdinal("Orden")),
                IsClickable = reader.GetBoolean(reader.GetOrdinal("IsClickable")),
                Habilitado = reader.GetBoolean(reader.GetOrdinal("Habilitado"))
            });
        }

        return modulos;
    }
}
