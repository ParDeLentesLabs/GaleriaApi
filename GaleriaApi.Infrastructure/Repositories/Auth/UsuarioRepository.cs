using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System.Data;

namespace GaleriaApi.Infrastructure.Repositories.Auth;

public sealed class UsuarioRepository : BaseRepository, IUsuarioRepository
{
    public UsuarioRepository(IConfiguration configuration) : base(configuration)
    {
    }

    public async Task<int> InsertarUsuarioAsync(string nombre, string? apellido, string email, string emailNormalizado, string? nombreUsuario, byte[] passwordHash, byte[] passwordSalt, string hashAlgorithm, int iteraciones)
    {
        using var connection = CreateConnection();
        using var command = CreateCommand(connection, "dbo.sp_Usuario_Insertar");

        AddParameter(command, "@Nombre", nombre);
        AddParameter(command, "@Apellido", apellido);
        AddParameter(command, "@Email", email);
        AddParameter(command, "@EmailNormalizado", emailNormalizado);
        AddParameter(command, "@NombreUsuario", nombreUsuario);
        AddParameter(command, "@PasswordHash", passwordHash);
        AddParameter(command, "@PasswordSalt", passwordSalt);
        AddParameter(command, "@HashAlgorithm", hashAlgorithm);
        AddParameter(command, "@Iteraciones", iteraciones);

        await connection.OpenAsync();
        var result = await command.ExecuteScalarAsync();
        return Convert.ToInt32(result);
    }

    public async Task<Usuario?> ObtenerPorEmailONombreUsuarioAsync(string? emailNormalizado, string? nombreUsuario)
    {
        using var connection = CreateConnection();
        using var command = CreateCommand(connection, "dbo.sp_Usuario_ObtenerPorEmailONombreUsuario");

        AddParameter(command, "@EmailNormalizado", emailNormalizado);
        AddParameter(command, "@NombreUsuario", nombreUsuario);

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();

        if (await reader.ReadAsync())
        {
            return MapUsuarioFromReader(reader);
        }

        return null;
    }

    public async Task<bool> ExistePorEmailAsync(string email)
    {
        using var connection = CreateConnection();
        using var command = CreateCommand(connection, "dbo.sp_Usuario_ExistePorEmail");

        AddParameter(command, "@Email", email);

        await connection.OpenAsync();
        var result = await command.ExecuteScalarAsync();

        return result != null && result != DBNull.Value;
    }

    public async Task<Usuario?> ObtenerPorIdAsync(int usuarioId)
    {
        using var connection = CreateConnection();
        using var command = CreateCommand(connection, "dbo.sp_Usuario_ObtenerPorId");

        AddParameter(command, "@UsuarioId", usuarioId);

        await connection.OpenAsync();

        Usuario? usuario = null;
        var traeLasMarcas = false;
        await using (var reader = await command.ExecuteReaderAsync())
        {
            if (await reader.ReadAsync())
            {
                traeLasMarcas = HasColumn(reader, "IsSuperAdmin") && HasColumn(reader, "IsProtectedSystemUser");
                usuario = MapUsuarioSimpleFromReader(reader);
            }
        }

        // B-54: sp_Usuario_ObtenerPorId no devuelve IsSuperAdmin ni IsProtectedSystemUser y el mapeo las dejaba en falso, así que las
        // reglas de Accesos (el usuario protegido, quién es SuperAdmin) no las veían. Se leen de la tabla, como hace ListarAsync.
        if (usuario is not null && !traeLasMarcas)
        {
            var marcas = await ObtenerFlagsUsuariosAsync(connection, usuarioId);
            if (marcas.TryGetValue(usuarioId, out var m))
            {
                usuario.IsSuperAdmin = m.isSuperAdmin;
                usuario.IsProtectedSystemUser = m.isProtectedSystemUser;
            }
        }

        return usuario;
    }

    public async Task<int> ActualizarAsync(int usuarioId, string nombre, string? apellido, string email, string? nombreUsuario, string? telefono, string? estado)
    {
        using var connection = CreateConnection();
        using var command = CreateCommand(connection, "dbo.sp_Usuario_Actualizar");

        AddParameter(command, "@UsuarioId", usuarioId);
        AddParameter(command, "@Nombre", nombre);
        AddParameter(command, "@Apellido", apellido);
        AddParameter(command, "@Email", email);
        AddParameter(command, "@NombreUsuario", nombreUsuario);
        AddParameter(command, "@Telefono", telefono);
        AddParameter(command, "@Estado", estado);

        await connection.OpenAsync();
        var result = await command.ExecuteScalarAsync();
        return Convert.ToInt32(result);
    }

    public async Task<bool> ActualizarEstadoAsync(int usuarioId, string estado)
    {
        using var connection = CreateConnection();
        using var command = new SqlCommand(
            @"UPDATE dbo.Usuario
              SET Estado = @Estado,
                  FechaModificacion = SYSUTCDATETIME()
              WHERE UsuarioId = @UsuarioId;",
            connection)
        {
            CommandType = CommandType.Text
        };

        command.Parameters.AddWithValue("@UsuarioId", usuarioId);
        command.Parameters.AddWithValue("@Estado", estado);

        await connection.OpenAsync();
        var rows = await command.ExecuteNonQueryAsync();
        return rows > 0;
    }

    /// <summary>
    /// Cambia la contrasena. No habia forma de hacerlo desde la aplicacion: si alguien
    /// la olvidaba, la unica salida era crearle otro usuario o tocar la base a mano.
    /// </summary>
    public async Task<bool> ActualizarPasswordAsync(
        int usuarioId, byte[] passwordHash, byte[] passwordSalt, string hashAlgorithm, int iteraciones)
    {
        using var connection = CreateConnection();
        using var command = new SqlCommand(
            @"UPDATE dbo.Usuario
              SET PasswordHash      = @PasswordHash,
                  PasswordSalt      = @PasswordSalt,
                  HashAlgorithm     = @HashAlgorithm,
                  Iteraciones       = @Iteraciones,
                  FechaModificacion = SYSUTCDATETIME()
              WHERE UsuarioId = @UsuarioId;",
            connection)
        {
            CommandType = CommandType.Text
        };

        command.Parameters.AddWithValue("@UsuarioId", usuarioId);
        command.Parameters.AddWithValue("@PasswordHash", passwordHash);
        command.Parameters.AddWithValue("@PasswordSalt", passwordSalt);
        command.Parameters.AddWithValue("@HashAlgorithm", hashAlgorithm);
        command.Parameters.AddWithValue("@Iteraciones", iteraciones);

        await connection.OpenAsync();
        return await command.ExecuteNonQueryAsync() > 0;
    }

    /// <summary>
    /// Credenciales por id. sp_Usuario_ObtenerPorId no devuelve el hash, asi que sin
    /// esto no habia forma de comprobar la clave actual al cambiarla.
    /// </summary>
    public async Task<(byte[] Hash, byte[] Salt, int Iteraciones)?> ObtenerCredencialesAsync(int usuarioId)
    {
        using var connection = CreateConnection();
        using var command = new SqlCommand(
            @"SELECT PasswordHash, PasswordSalt, ISNULL(Iteraciones, 0)
              FROM dbo.Usuario WHERE UsuarioId = @UsuarioId;",
            connection)
        {
            CommandType = CommandType.Text
        };
        command.Parameters.AddWithValue("@UsuarioId", usuarioId);

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync() || reader.IsDBNull(0) || reader.IsDBNull(1))
        {
            return null;
        }

        return ((byte[])reader[0], (byte[])reader[1], reader.GetInt32(2));
    }

    /// <summary>Comprueba si otro usuario ya tiene ese correo (el correo es la identidad).</summary>
    public async Task<bool> ExisteOtroConEmailAsync(int usuarioId, string emailNormalizado)
    {
        using var connection = CreateConnection();
        using var command = new SqlCommand(
            @"SELECT COUNT(1) FROM dbo.Usuario
              WHERE UsuarioId <> @UsuarioId
                AND UPPER(LTRIM(RTRIM(Email))) = @Email
                AND ISNULL(Estado,'') <> 'Eliminado';",
            connection)
        {
            CommandType = CommandType.Text
        };

        command.Parameters.AddWithValue("@UsuarioId", usuarioId);
        command.Parameters.AddWithValue("@Email", emailNormalizado);

        await connection.OpenAsync();
        return Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;
    }

    public async Task<List<Usuario>> ListarAsync()
    {
        var usuarios = new List<Usuario>();

        using var connection = CreateConnection();
        using var command = CreateCommand(connection, "dbo.sp_Usuarios_Listar");

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();

        var hasIsSuperAdmin = HasColumn(reader, "IsSuperAdmin");
        var hasIsProtectedSystemUser = HasColumn(reader, "IsProtectedSystemUser");

        while (await reader.ReadAsync())
        {
            usuarios.Add(MapUsuarioSimpleFromReader(reader));
        }

        if (!hasIsSuperAdmin || !hasIsProtectedSystemUser)
        {
            await reader.CloseAsync();

            var flagsByUser = await ObtenerFlagsUsuariosAsync(connection);
            foreach (var usuario in usuarios)
            {
                if (!flagsByUser.TryGetValue(usuario.UsuarioId, out var flags))
                {
                    continue;
                }

                if (!hasIsSuperAdmin)
                {
                    usuario.IsSuperAdmin = flags.isSuperAdmin;
                }

                if (!hasIsProtectedSystemUser)
                {
                    usuario.IsProtectedSystemUser = flags.isProtectedSystemUser;
                }
            }
        }

        return usuarios;
    }

    private static async Task<Dictionary<int, (bool isSuperAdmin, bool isProtectedSystemUser)>> ObtenerFlagsUsuariosAsync(SqlConnection connection, int? soloElUsuario = null)
    {
        var flagsByUser = new Dictionary<int, (bool isSuperAdmin, bool isProtectedSystemUser)>();

        using var command = new SqlCommand(
            soloElUsuario is null
                ? @"SELECT UsuarioId, IsSuperAdmin, IsProtectedSystemUser
                    FROM dbo.Usuario;"
                : @"SELECT UsuarioId, IsSuperAdmin, IsProtectedSystemUser
                    FROM dbo.Usuario
                    WHERE UsuarioId = @UsuarioId;",
            connection)
        {
            CommandType = CommandType.Text
        };
        if (soloElUsuario is not null)
        {
            command.Parameters.Add("@UsuarioId", SqlDbType.Int).Value = soloElUsuario.Value;
        }

        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var usuarioId = reader.GetInt32(reader.GetOrdinal("UsuarioId"));
            var isSuperAdmin = !reader.IsDBNull(reader.GetOrdinal("IsSuperAdmin")) && reader.GetBoolean(reader.GetOrdinal("IsSuperAdmin"));
            var isProtectedSystemUser = !reader.IsDBNull(reader.GetOrdinal("IsProtectedSystemUser")) && reader.GetBoolean(reader.GetOrdinal("IsProtectedSystemUser"));

            flagsByUser[usuarioId] = (isSuperAdmin, isProtectedSystemUser);
        }

        return flagsByUser;
    }

    private static Usuario MapUsuarioFromReader(SqlDataReader reader)
    {
        var hasIsSuperAdmin = HasColumn(reader, "IsSuperAdmin");
        var hasIsProtectedSystemUser = HasColumn(reader, "IsProtectedSystemUser");
        var hasEmpresaId = HasColumn(reader, "EmpresaId");
        var hasRazonSocial = HasColumn(reader, "RazonSocial");
        var hasNombreComercial = HasColumn(reader, "NombreComercial");
        var hasRuc = HasColumn(reader, "Ruc");
        var hasEmpresaDireccion = HasColumn(reader, "EmpresaDireccion");
        var hasEmpresaTelefono = HasColumn(reader, "EmpresaTelefono");
        var hasEmpresaEmail = HasColumn(reader, "EmpresaEmail");
        var hasEmpresaLogo = HasColumn(reader, "EmpresaLogo");

        return new Usuario
        {
            UsuarioId = reader.GetInt32(reader.GetOrdinal("UsuarioId")),
            Nombre = reader.GetString(reader.GetOrdinal("Nombre")),
            Apellido = reader.IsDBNull(reader.GetOrdinal("Apellido")) ? null : reader.GetString(reader.GetOrdinal("Apellido")),
            Email = reader.GetString(reader.GetOrdinal("Email")),
            EmailNormalizado = reader.GetString(reader.GetOrdinal("EmailNormalizado")),
            NombreUsuario = reader.IsDBNull(reader.GetOrdinal("NombreUsuario")) ? null : reader.GetString(reader.GetOrdinal("NombreUsuario")),
            PasswordHash = reader["PasswordHash"] as byte[],
            PasswordSalt = reader["PasswordSalt"] as byte[],
            HashAlgorithm = reader.GetString(reader.GetOrdinal("HashAlgorithm")),
            Iteraciones = reader.GetInt32(reader.GetOrdinal("Iteraciones")),
            ImagenPerfil = reader.IsDBNull(reader.GetOrdinal("ImagenPerfil")) ? null : reader.GetString(reader.GetOrdinal("ImagenPerfil")),
            Telefono = reader.IsDBNull(reader.GetOrdinal("Telefono")) ? null : reader.GetString(reader.GetOrdinal("Telefono")),
            Estado = reader.GetString(reader.GetOrdinal("Estado")),
            IsSuperAdmin = hasIsSuperAdmin && !reader.IsDBNull(reader.GetOrdinal("IsSuperAdmin")) && reader.GetBoolean(reader.GetOrdinal("IsSuperAdmin")),
            IsProtectedSystemUser = hasIsProtectedSystemUser && !reader.IsDBNull(reader.GetOrdinal("IsProtectedSystemUser")) && reader.GetBoolean(reader.GetOrdinal("IsProtectedSystemUser")),
            FechaCreacion = reader.GetDateTime(reader.GetOrdinal("FechaCreacion")),
            EmpresaId = hasEmpresaId && !reader.IsDBNull(reader.GetOrdinal("EmpresaId")) ? reader.GetInt32(reader.GetOrdinal("EmpresaId")) : null,
            RazonSocial = hasRazonSocial && !reader.IsDBNull(reader.GetOrdinal("RazonSocial")) ? reader.GetString(reader.GetOrdinal("RazonSocial")) : null,
            NombreComercial = hasNombreComercial && !reader.IsDBNull(reader.GetOrdinal("NombreComercial")) ? reader.GetString(reader.GetOrdinal("NombreComercial")) : null,
            Ruc = hasRuc && !reader.IsDBNull(reader.GetOrdinal("Ruc")) ? reader.GetString(reader.GetOrdinal("Ruc")) : null,
            EmpresaDireccion = hasEmpresaDireccion && !reader.IsDBNull(reader.GetOrdinal("EmpresaDireccion")) ? reader.GetString(reader.GetOrdinal("EmpresaDireccion")) : null,
            EmpresaTelefono = hasEmpresaTelefono && !reader.IsDBNull(reader.GetOrdinal("EmpresaTelefono")) ? reader.GetString(reader.GetOrdinal("EmpresaTelefono")) : null,
            EmpresaEmail = hasEmpresaEmail && !reader.IsDBNull(reader.GetOrdinal("EmpresaEmail")) ? reader.GetString(reader.GetOrdinal("EmpresaEmail")) : null,
            EmpresaLogo = hasEmpresaLogo && !reader.IsDBNull(reader.GetOrdinal("EmpresaLogo")) ? reader.GetString(reader.GetOrdinal("EmpresaLogo")) : null
        };
    }

    private static Usuario MapUsuarioSimpleFromReader(SqlDataReader reader)
    {
        var hasIsSuperAdmin = HasColumn(reader, "IsSuperAdmin");
        var hasIsProtectedSystemUser = HasColumn(reader, "IsProtectedSystemUser");
        var hasEmpresaId = HasColumn(reader, "EmpresaId");
        var hasRazonSocial = HasColumn(reader, "RazonSocial");
        var hasNombreComercial = HasColumn(reader, "NombreComercial");
        var hasRuc = HasColumn(reader, "Ruc");
        var hasEmpresaDireccion = HasColumn(reader, "EmpresaDireccion");
        var hasEmpresaTelefono = HasColumn(reader, "EmpresaTelefono");
        var hasEmpresaEmail = HasColumn(reader, "EmpresaEmail");
        var hasEmpresaLogo = HasColumn(reader, "EmpresaLogo");

        return new Usuario
        {
            UsuarioId = reader.GetInt32(reader.GetOrdinal("UsuarioId")),
            Nombre = reader.GetString(reader.GetOrdinal("Nombre")),
            Apellido = reader.IsDBNull(reader.GetOrdinal("Apellido")) ? null : reader.GetString(reader.GetOrdinal("Apellido")),
            Email = reader.GetString(reader.GetOrdinal("Email")),
            NombreUsuario = reader.IsDBNull(reader.GetOrdinal("NombreUsuario")) ? null : reader.GetString(reader.GetOrdinal("NombreUsuario")),
            ImagenPerfil = reader.IsDBNull(reader.GetOrdinal("ImagenPerfil")) ? null : reader.GetString(reader.GetOrdinal("ImagenPerfil")),
            Telefono = reader.IsDBNull(reader.GetOrdinal("Telefono")) ? null : reader.GetString(reader.GetOrdinal("Telefono")),
            Estado = reader.GetString(reader.GetOrdinal("Estado")),
            IsSuperAdmin = hasIsSuperAdmin && !reader.IsDBNull(reader.GetOrdinal("IsSuperAdmin")) && reader.GetBoolean(reader.GetOrdinal("IsSuperAdmin")),
            IsProtectedSystemUser = hasIsProtectedSystemUser && !reader.IsDBNull(reader.GetOrdinal("IsProtectedSystemUser")) && reader.GetBoolean(reader.GetOrdinal("IsProtectedSystemUser")),
            FechaCreacion = reader.GetDateTime(reader.GetOrdinal("FechaCreacion")),
            EmpresaId = hasEmpresaId && !reader.IsDBNull(reader.GetOrdinal("EmpresaId")) ? reader.GetInt32(reader.GetOrdinal("EmpresaId")) : null,
            RazonSocial = hasRazonSocial && !reader.IsDBNull(reader.GetOrdinal("RazonSocial")) ? reader.GetString(reader.GetOrdinal("RazonSocial")) : null,
            NombreComercial = hasNombreComercial && !reader.IsDBNull(reader.GetOrdinal("NombreComercial")) ? reader.GetString(reader.GetOrdinal("NombreComercial")) : null,
            Ruc = hasRuc && !reader.IsDBNull(reader.GetOrdinal("Ruc")) ? reader.GetString(reader.GetOrdinal("Ruc")) : null,
            EmpresaDireccion = hasEmpresaDireccion && !reader.IsDBNull(reader.GetOrdinal("EmpresaDireccion")) ? reader.GetString(reader.GetOrdinal("EmpresaDireccion")) : null,
            EmpresaTelefono = hasEmpresaTelefono && !reader.IsDBNull(reader.GetOrdinal("EmpresaTelefono")) ? reader.GetString(reader.GetOrdinal("EmpresaTelefono")) : null,
            EmpresaEmail = hasEmpresaEmail && !reader.IsDBNull(reader.GetOrdinal("EmpresaEmail")) ? reader.GetString(reader.GetOrdinal("EmpresaEmail")) : null,
            EmpresaLogo = hasEmpresaLogo && !reader.IsDBNull(reader.GetOrdinal("EmpresaLogo")) ? reader.GetString(reader.GetOrdinal("EmpresaLogo")) : null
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
