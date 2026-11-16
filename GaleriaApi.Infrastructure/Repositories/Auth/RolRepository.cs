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
                IsSystemRole = hasIsSystemRole && !reader.IsDBNull(reader.GetOrdinal("IsSystemRole")) && reader.GetBoolean(reader.GetOrdinal("IsSystemRole")),
                SoloLectura = HasColumn(reader, "SoloLectura") && !reader.IsDBNull(reader.GetOrdinal("SoloLectura")) && reader.GetBoolean(reader.GetOrdinal("SoloLectura")),
                Activo = !HasColumn(reader, "Activo") || reader.IsDBNull(reader.GetOrdinal("Activo")) || reader.GetBoolean(reader.GetOrdinal("Activo"))
            });
        }

        await CompletarMarcasAsync(roles);
        return roles;
    }

    /// <summary>
    /// El procedimiento sp_Roles_Listar no devuelve las columnas nuevas, asi que salian
    /// siempre con su valor por defecto y ningun rol figuraba archivado ni de solo
    /// lectura. Se completan leyendo la tabla directamente.
    /// </summary>
    private async Task CompletarMarcasAsync(List<Rol> roles)
    {
        if (roles.Count == 0) return;

        const string sql = """
            SELECT RoleId,
                   ISNULL(Activo, 1)      AS Activo,
                   ISNULL(SoloLectura, 0) AS SoloLectura
            FROM dbo.Roles;
            """;

        try
        {
            using var connection = CreateConnection();
            using var command = new SqlCommand(sql, connection) { CommandType = CommandType.Text };
            await connection.OpenAsync();
            using var reader = await command.ExecuteReaderAsync();

            var marcas = new Dictionary<int, (bool Activo, bool SoloLectura)>();
            while (await reader.ReadAsync())
            {
                marcas[reader.GetInt32(0)] = (reader.GetBoolean(1), reader.GetBoolean(2));
            }

            foreach (var rol in roles)
            {
                if (!marcas.TryGetValue(rol.RoleId, out var m)) continue;
                rol.Activo = m.Activo;
                rol.SoloLectura = m.SoloLectura;
            }
        }
        catch
        {
            // Si las columnas aun no existen, los roles quedan como activos.
        }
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

    /// <summary>
    /// El usuario solo consulta si TODOS sus roles son de solo lectura. Se pregunta
    /// directo a la tabla porque el procedimiento que lista los roles no devuelve la
    /// marca, y de ahi salia siempre en falso: el Lector podia escribir.
    /// </summary>
    /// <summary>
    /// Todos los pares usuario-rol de una vez. La pantalla de Accesos pedia los roles
    /// usuario por usuario: con 40 usuarios eran 40 conexiones al SQL remoto y la
    /// lista tardaba 9 segundos, lo bastante para que el navegador abortara.
    /// </summary>
    public async Task<Dictionary<int, List<string>>> ListarRolesDeTodosAsync()
    {
        const string sql = """
            SELECT ur.UsuarioId, r.Name
            FROM dbo.UsuarioRoles ur
            INNER JOIN dbo.Roles r ON r.RoleId = ur.RolId;
            """;

        var mapa = new Dictionary<int, List<string>>();

        using var connection = CreateConnection();
        using var command = new SqlCommand(sql, connection) { CommandType = CommandType.Text };
        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var id = reader.GetInt32(0);
            if (!mapa.TryGetValue(id, out var lista))
            {
                lista = [];
                mapa[id] = lista;
            }
            lista.Add(reader.GetString(1));
        }

        return mapa;
    }

    public async Task<bool> EsSoloLecturaAsync(int usuarioId)
    {
        const string sql = """
            SELECT CASE
                     WHEN COUNT(1) = 0 THEN 0
                     WHEN SUM(CASE WHEN ISNULL(r.SoloLectura, 0) = 0 THEN 1 ELSE 0 END) = 0 THEN 1
                     ELSE 0
                   END
            FROM dbo.UsuarioRoles ur
            INNER JOIN dbo.Roles r ON r.RoleId = ur.RolId
            WHERE ur.UsuarioId = @UsuarioId;
            """;

        try
        {
            using var connection = CreateConnection();
            using var command = new SqlCommand(sql, connection) { CommandType = CommandType.Text };
            command.Parameters.AddWithValue("@UsuarioId", usuarioId);
            await connection.OpenAsync();
            var valor = await command.ExecuteScalarAsync();
            return valor is not null && valor != DBNull.Value && Convert.ToInt32(valor) == 1;
        }
        catch
        {
            // Si la columna aun no existe, nadie queda bloqueado por error.
            return false;
        }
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
