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

    /// <summary>Todos los roles de la persona, en cualquiera de sus galerías, una vez cada uno.</summary>
    public Task<List<Rol>> ListarPorUsuarioAsync(int usuarioId) => ListarPorUsuarioEnGaleriaAsync(usuarioId, null);

    /// <summary>
    /// Los roles que tiene en esa galería: los dados para esa galería y los que valen en todas (EmpresaId NULL). Sin
    /// galería, todos. Con roles por galería el mismo rol puede estar en varias filas: se lista una vez.
    /// </summary>
    public async Task<List<Rol>> ListarPorUsuarioEnGaleriaAsync(int usuarioId, int? empresaId)
    {
        const string sql = """
            SELECT DISTINCT r.RoleId, r.Name
            FROM dbo.UsuarioRoles ur
            INNER JOIN dbo.Roles r ON r.RoleId = ur.RolId
            WHERE ur.UsuarioId = @UsuarioId
              AND (@EmpresaId IS NULL OR ur.EmpresaId IS NULL OR ur.EmpresaId = @EmpresaId);
            """;

        var roles = new List<Rol>();
        using var connection = CreateConnection();
        using var command = new SqlCommand(sql, connection) { CommandType = CommandType.Text };
        command.Parameters.AddWithValue("@UsuarioId", usuarioId);
        command.Parameters.Add("@EmpresaId", SqlDbType.Int).Value = (object?)empresaId ?? DBNull.Value;

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            roles.Add(new Rol { RoleId = reader.GetInt32(0), Name = reader.GetString(1) });
        }

        return roles;
    }

    /// <summary>
    /// Le da el rol en esa galería (null = en todas). Si ya lo tiene ahí, o lo tiene para todas, no hace nada. Darlo para
    /// todas reemplaza las filas de ese rol por galería.
    /// </summary>
    public async Task AsignarRolEnGaleriaAsync(int usuarioId, int rolId, int? empresaId)
    {
        const string sql = """
            SET XACT_ABORT ON;
            BEGIN TRAN;
            IF @EmpresaId IS NULL
            BEGIN
                DELETE FROM dbo.UsuarioRoles WHERE UsuarioId = @UsuarioId AND RolId = @RolId AND EmpresaId IS NOT NULL;
                IF NOT EXISTS (SELECT 1 FROM dbo.UsuarioRoles WITH (UPDLOCK, HOLDLOCK)
                               WHERE UsuarioId = @UsuarioId AND RolId = @RolId AND EmpresaId IS NULL)
                    INSERT INTO dbo.UsuarioRoles (UsuarioId, RolId, EmpresaId, FechaCreacion, AsignadoEn)
                    VALUES (@UsuarioId, @RolId, NULL, SYSUTCDATETIME(), SYSUTCDATETIME());
            END
            ELSE IF NOT EXISTS (SELECT 1 FROM dbo.UsuarioRoles WITH (UPDLOCK, HOLDLOCK)
                                WHERE UsuarioId = @UsuarioId AND RolId = @RolId
                                  AND (EmpresaId IS NULL OR EmpresaId = @EmpresaId))
                INSERT INTO dbo.UsuarioRoles (UsuarioId, RolId, EmpresaId, FechaCreacion, AsignadoEn)
                VALUES (@UsuarioId, @RolId, @EmpresaId, SYSUTCDATETIME(), SYSUTCDATETIME());
            COMMIT;
            """;

        using var connection = CreateConnection();
        using var command = new SqlCommand(sql, connection) { CommandType = CommandType.Text };
        command.Parameters.AddWithValue("@UsuarioId", usuarioId);
        command.Parameters.AddWithValue("@RolId", rolId);
        command.Parameters.Add("@EmpresaId", SqlDbType.Int).Value = (object?)empresaId ?? DBNull.Value;
        await connection.OpenAsync();
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Le quita el rol en esa galería. Si lo tenía para todas sus galerías, la fila general se cambia por una en cada una
    /// de <paramref name="otrasGalerias"/>: deja de tenerlo solo en esta.
    /// </summary>
    public async Task<bool> RevocarRolEnGaleriaAsync(int usuarioId, int rolId, int empresaId, IReadOnlyCollection<int> otrasGalerias)
    {
        const string sql = """
            SET XACT_ABORT ON;
            BEGIN TRAN;
            DECLARE @Quitadas int = 0;
            IF EXISTS (SELECT 1 FROM dbo.UsuarioRoles WITH (UPDLOCK, HOLDLOCK)
                       WHERE UsuarioId = @UsuarioId AND RolId = @RolId AND EmpresaId IS NULL)
            BEGIN
                INSERT INTO dbo.UsuarioRoles (UsuarioId, RolId, EmpresaId, FechaCreacion, AsignadoEn)
                SELECT @UsuarioId, @RolId, CAST(o.value AS int), SYSUTCDATETIME(), SYSUTCDATETIME()
                FROM STRING_SPLIT(@Otras, ',') o
                WHERE LTRIM(o.value) <> '' AND CAST(o.value AS int) <> @EmpresaId
                  AND NOT EXISTS (SELECT 1 FROM dbo.UsuarioRoles x
                                  WHERE x.UsuarioId = @UsuarioId AND x.RolId = @RolId AND x.EmpresaId = CAST(o.value AS int));
                DELETE FROM dbo.UsuarioRoles WHERE UsuarioId = @UsuarioId AND RolId = @RolId AND EmpresaId IS NULL;
                SET @Quitadas = @@ROWCOUNT;
            END
            DELETE FROM dbo.UsuarioRoles WHERE UsuarioId = @UsuarioId AND RolId = @RolId AND EmpresaId = @EmpresaId;
            SET @Quitadas = @Quitadas + @@ROWCOUNT;
            COMMIT;
            SELECT @Quitadas;
            """;

        using var connection = CreateConnection();
        using var command = new SqlCommand(sql, connection) { CommandType = CommandType.Text };
        command.Parameters.AddWithValue("@UsuarioId", usuarioId);
        command.Parameters.AddWithValue("@RolId", rolId);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Otras", string.Join(',', otrasGalerias));
        await connection.OpenAsync();
        var quitadas = await command.ExecuteScalarAsync();
        return quitadas is not null && quitadas != DBNull.Value && Convert.ToInt32(quitadas) > 0;
    }

    /// <summary>
    /// Quita los roles de las galerías que la persona ya no tiene y, en las que tiene sin ningún rol, le da los que tiene
    /// en <paramref name="copiarDe"/> (o, si esa no es suya, en la primera de sus galerías que tenga roles).
    /// </summary>
    public async Task AjustarRolesAGaleriasAsync(int usuarioId, IReadOnlyCollection<int> galerias, int? copiarDe)
    {
        const string sql = """
            SET XACT_ABORT ON;
            BEGIN TRAN;
            DECLARE @Galerias TABLE (EmpresaId int PRIMARY KEY);
            INSERT INTO @Galerias (EmpresaId)
            SELECT DISTINCT CAST(value AS int) FROM STRING_SPLIT(@Lista, ',') WHERE LTRIM(value) <> '';

            DELETE ur FROM dbo.UsuarioRoles ur
            WHERE ur.UsuarioId = @UsuarioId AND ur.EmpresaId IS NOT NULL
              AND NOT EXISTS (SELECT 1 FROM @Galerias g WHERE g.EmpresaId = ur.EmpresaId);

            IF NOT EXISTS (SELECT 1 FROM dbo.UsuarioRoles WHERE UsuarioId = @UsuarioId AND EmpresaId IS NULL)
            BEGIN
                DECLARE @Modelo int =
                    CASE WHEN EXISTS (SELECT 1 FROM dbo.UsuarioRoles WHERE UsuarioId = @UsuarioId AND EmpresaId = @CopiarDe)
                         THEN @CopiarDe
                         ELSE (SELECT TOP 1 ur.EmpresaId FROM dbo.UsuarioRoles ur
                               JOIN @Galerias g ON g.EmpresaId = ur.EmpresaId
                               WHERE ur.UsuarioId = @UsuarioId ORDER BY ur.UsuarioRolId) END;

                IF @Modelo IS NOT NULL
                    INSERT INTO dbo.UsuarioRoles (UsuarioId, RolId, EmpresaId, FechaCreacion, AsignadoEn)
                    SELECT @UsuarioId, m.RolId, g.EmpresaId, SYSUTCDATETIME(), SYSUTCDATETIME()
                    FROM @Galerias g
                    CROSS JOIN (SELECT DISTINCT RolId FROM dbo.UsuarioRoles WHERE UsuarioId = @UsuarioId AND EmpresaId = @Modelo) m
                    WHERE NOT EXISTS (SELECT 1 FROM dbo.UsuarioRoles x WHERE x.UsuarioId = @UsuarioId AND x.EmpresaId = g.EmpresaId);
            END
            COMMIT;
            """;

        using var connection = CreateConnection();
        using var command = new SqlCommand(sql, connection) { CommandType = CommandType.Text };
        command.Parameters.AddWithValue("@UsuarioId", usuarioId);
        command.Parameters.AddWithValue("@Lista", string.Join(',', galerias));
        command.Parameters.Add("@CopiarDe", SqlDbType.Int).Value = (object?)copiarDe ?? DBNull.Value;
        await connection.OpenAsync();
        await command.ExecuteNonQueryAsync();
    }

    public async Task<List<(int? EmpresaId, string Rol)>> ListarRolesPorGaleriaAsync(int usuarioId)
    {
        const string sql = """
            SELECT DISTINCT ur.EmpresaId, r.Name
            FROM dbo.UsuarioRoles ur
            INNER JOIN dbo.Roles r ON r.RoleId = ur.RolId
            WHERE ur.UsuarioId = @UsuarioId;
            """;

        var lista = new List<(int? EmpresaId, string Rol)>();
        using var connection = CreateConnection();
        using var command = new SqlCommand(sql, connection) { CommandType = CommandType.Text };
        command.Parameters.AddWithValue("@UsuarioId", usuarioId);
        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            lista.Add((reader.IsDBNull(0) ? null : reader.GetInt32(0), reader.GetString(1)));
        }

        return lista;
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
    public Task<Dictionary<int, List<string>>> ListarRolesDeTodosAsync() => ListarRolesDeTodosEnGaleriaAsync(null);

    /// <summary>Los roles de cada persona en esa galería (los de la galería y los que valen en todas); sin galería, todos.</summary>
    public async Task<Dictionary<int, List<string>>> ListarRolesDeTodosEnGaleriaAsync(int? empresaId)
    {
        const string sql = """
            SELECT DISTINCT ur.UsuarioId, r.Name
            FROM dbo.UsuarioRoles ur
            INNER JOIN dbo.Roles r ON r.RoleId = ur.RolId
            WHERE (@EmpresaId IS NULL OR ur.EmpresaId IS NULL OR ur.EmpresaId = @EmpresaId);
            """;

        var mapa = new Dictionary<int, List<string>>();

        using var connection = CreateConnection();
        using var command = new SqlCommand(sql, connection) { CommandType = CommandType.Text };
        command.Parameters.Add("@EmpresaId", SqlDbType.Int).Value = (object?)empresaId ?? DBNull.Value;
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

    public Task<bool> EsSoloLecturaAsync(int usuarioId) => EsSoloLecturaEnGaleriaAsync(usuarioId, null);

    public async Task<bool> EsSoloLecturaEnGaleriaAsync(int usuarioId, int? empresaId)
    {
        const string sql = """
            SELECT CASE
                     WHEN COUNT(1) = 0 THEN 0
                     WHEN SUM(CASE WHEN ISNULL(r.SoloLectura, 0) = 0 THEN 1 ELSE 0 END) = 0 THEN 1
                     ELSE 0
                   END
            FROM dbo.UsuarioRoles ur
            INNER JOIN dbo.Roles r ON r.RoleId = ur.RolId
            WHERE ur.UsuarioId = @UsuarioId
              AND (@EmpresaId IS NULL OR ur.EmpresaId IS NULL OR ur.EmpresaId = @EmpresaId);
            """;

        try
        {
            using var connection = CreateConnection();
            using var command = new SqlCommand(sql, connection) { CommandType = CommandType.Text };
            command.Parameters.AddWithValue("@UsuarioId", usuarioId);
            command.Parameters.Add("@EmpresaId", SqlDbType.Int).Value = (object?)empresaId ?? DBNull.Value;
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
