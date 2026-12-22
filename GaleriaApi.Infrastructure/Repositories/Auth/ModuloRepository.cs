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

    /// <summary>
    /// Como sp_Modulos_ListarPorUsuario, pero solo con los roles que tiene en esa galería: los de la galería y los que
    /// valen en todas (EmpresaId NULL).
    /// </summary>
    public async Task<List<Modulo>> ListarPorUsuarioEnGaleriaAsync(int usuarioId, int? empresaId)
    {
        const string sql = """
            SELECT DISTINCT
                m.ModuloId, m.Nombre, m.ParentModuloId, m.Url, m.Icono, m.Orden, m.IsClickable, m.Habilitado,
                CASE WHEN m.ParentModuloId IS NULL THEN m.ModuloId ELSE m.ParentModuloId END AS GrupoOrden,
                CASE WHEN m.ParentModuloId IS NULL THEN 0 ELSE 1 END AS TipoOrden
            FROM dbo.Modulos m
            INNER JOIN dbo.RoleModulos rm ON m.ModuloId = rm.ModuloId
            INNER JOIN dbo.UsuarioRoles ur ON rm.RoleId = ur.RolId
            WHERE ur.UsuarioId = @UsuarioId
              AND (@EmpresaId IS NULL OR ur.EmpresaId IS NULL OR ur.EmpresaId = @EmpresaId)
              AND rm.PermiteVer = 1
              AND m.Habilitado = 1
            ORDER BY GrupoOrden, TipoOrden, m.Orden;
            """;

        var modulos = new List<Modulo>();
        using var connection = CreateConnection();
        using var command = new SqlCommand(sql, connection) { CommandType = CommandType.Text };
        command.Parameters.AddWithValue("@UsuarioId", usuarioId);
        command.Parameters.Add("@EmpresaId", SqlDbType.Int).Value = (object?)empresaId ?? DBNull.Value;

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
            // Se devuelven tambien los modulos de primer nivel. Antes se excluian con
            // ParentModuloId IS NOT NULL porque se los trataba como simples cabeceras de
            // grupo, pero Tiendas y Contratos son pantallas propias sin submodulos: la
            // pantalla de Accesos los mostraba siempre desmarcados aunque el rol los
            // tuviera, y al guardar se perdian.
            @"SELECT DISTINCT rm.ModuloId
              FROM dbo.RoleModulos rm
              INNER JOIN dbo.Modulos m ON m.ModuloId = rm.ModuloId
              WHERE rm.RoleId = @RoleId
                AND ISNULL(m.Habilitado, 1) = 1;",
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

    /// <summary>
    /// Los módulos de todos los roles en una sola consulta (mismo criterio que ListarModuloIdsPorRolAsync).
    /// La matriz de Accesos pedía rol por rol y en paralelo, una conexión por rol: con 15 roles el pool
    /// tenía que abrir conexiones nuevas de a una y la pantalla tardaba varios segundos.
    /// </summary>
    public async Task<Dictionary<int, List<int>>> ListarModuloIdsDeTodosLosRolesAsync()
    {
        var porRol = new Dictionary<int, List<int>>();

        using var connection = CreateConnection();
        using var command = new SqlCommand(
            @"SELECT DISTINCT rm.RoleId, rm.ModuloId
              FROM dbo.RoleModulos rm
              INNER JOIN dbo.Modulos m ON m.ModuloId = rm.ModuloId
              WHERE ISNULL(m.Habilitado, 1) = 1;",
            connection)
        {
            CommandType = CommandType.Text
        };

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            var roleId = reader.GetInt32(0);
            if (!porRol.TryGetValue(roleId, out var moduloIds))
            {
                moduloIds = [];
                porRol[roleId] = moduloIds;
            }
            moduloIds.Add(reader.GetInt32(1));
        }

        return porRol;
    }

    public async Task ReemplazarModulosPorRolAsync(int roleId, IReadOnlyCollection<int> moduloIds)
    {
        using var connection = CreateConnection();
        await connection.OpenAsync();

        using var transaction = await connection.BeginTransactionAsync();

        try
        {
            // 1. Actualiza RolPermisos (sistema de permisos RBAC)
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

            // 2. Actualiza RoleModulos (tabla usada por sp_Modulos_ListarPorUsuario para construir el menú)
            using (var deleteRoleModulosCommand = new SqlCommand(
                @"DELETE FROM dbo.RoleModulos WHERE RoleId = @RoleId;",
                connection,
                (SqlTransaction)transaction))
            {
                deleteRoleModulosCommand.Parameters.AddWithValue("@RoleId", roleId);
                await deleteRoleModulosCommand.ExecuteNonQueryAsync();
            }

            foreach (var moduloId in moduloIds.Distinct().Where(x => x > 0))
            {
                // Inserta el módulo seleccionado y su padre (si existe) en un solo statement.
                // El padre es necesario para que ConstruirMenuJerarquico pueda armar el árbol de navegación.
                using var insertRoleModulosCommand = new SqlCommand(
                    @"INSERT INTO dbo.RoleModulos (RoleId, ModuloId, PermiteVer, FechaAsignacion)
                      SELECT @RoleId, ids.ModuloId, 1, SYSUTCDATETIME()
                      FROM (
                          SELECT @ModuloId AS ModuloId
                          UNION ALL
                          SELECT m.ParentModuloId
                          FROM dbo.Modulos m
                          WHERE m.ModuloId = @ModuloId
                            AND m.ParentModuloId IS NOT NULL
                      ) AS ids
                      WHERE NOT EXISTS (
                          SELECT 1 FROM dbo.RoleModulos rm2
                          WHERE rm2.RoleId = @RoleId AND rm2.ModuloId = ids.ModuloId
                      );",
                    connection,
                    (SqlTransaction)transaction);

                insertRoleModulosCommand.Parameters.AddWithValue("@RoleId", roleId);
                insertRoleModulosCommand.Parameters.AddWithValue("@ModuloId", moduloId);
                await insertRoleModulosCommand.ExecuteNonQueryAsync();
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
