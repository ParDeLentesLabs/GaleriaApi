using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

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
        using var reader = await command.ExecuteReaderAsync();

        if (await reader.ReadAsync())
        {
            return MapUsuarioSimpleFromReader(reader);
        }

        return null;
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

    public async Task<List<Usuario>> ListarAsync()
    {
        var usuarios = new List<Usuario>();

        using var connection = CreateConnection();
        using var command = CreateCommand(connection, "dbo.sp_Usuarios_Listar");

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            usuarios.Add(MapUsuarioSimpleFromReader(reader));
        }

        return usuarios;
    }

    private static Usuario MapUsuarioFromReader(SqlDataReader reader)
    {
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
            FechaCreacion = reader.GetDateTime(reader.GetOrdinal("FechaCreacion")),
            EmpresaId = reader.IsDBNull(reader.GetOrdinal("EmpresaId")) ? null : reader.GetInt32(reader.GetOrdinal("EmpresaId")),
            RazonSocial = reader.IsDBNull(reader.GetOrdinal("RazonSocial")) ? null : reader.GetString(reader.GetOrdinal("RazonSocial")),
            NombreComercial = reader.IsDBNull(reader.GetOrdinal("NombreComercial")) ? null : reader.GetString(reader.GetOrdinal("NombreComercial")),
            Ruc = reader.IsDBNull(reader.GetOrdinal("Ruc")) ? null : reader.GetString(reader.GetOrdinal("Ruc")),
            EmpresaDireccion = reader.IsDBNull(reader.GetOrdinal("EmpresaDireccion")) ? null : reader.GetString(reader.GetOrdinal("EmpresaDireccion")),
            EmpresaTelefono = reader.IsDBNull(reader.GetOrdinal("EmpresaTelefono")) ? null : reader.GetString(reader.GetOrdinal("EmpresaTelefono")),
            EmpresaEmail = reader.IsDBNull(reader.GetOrdinal("EmpresaEmail")) ? null : reader.GetString(reader.GetOrdinal("EmpresaEmail")),
            EmpresaLogo = reader.IsDBNull(reader.GetOrdinal("EmpresaLogo")) ? null : reader.GetString(reader.GetOrdinal("EmpresaLogo"))
        };
    }

    private static Usuario MapUsuarioSimpleFromReader(SqlDataReader reader)
    {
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
            FechaCreacion = reader.GetDateTime(reader.GetOrdinal("FechaCreacion")),
            EmpresaId = reader.IsDBNull(reader.GetOrdinal("EmpresaId")) ? null : reader.GetInt32(reader.GetOrdinal("EmpresaId")),
            RazonSocial = reader.IsDBNull(reader.GetOrdinal("RazonSocial")) ? null : reader.GetString(reader.GetOrdinal("RazonSocial")),
            NombreComercial = reader.IsDBNull(reader.GetOrdinal("NombreComercial")) ? null : reader.GetString(reader.GetOrdinal("NombreComercial")),
            Ruc = reader.IsDBNull(reader.GetOrdinal("Ruc")) ? null : reader.GetString(reader.GetOrdinal("Ruc")),
            EmpresaDireccion = reader.IsDBNull(reader.GetOrdinal("EmpresaDireccion")) ? null : reader.GetString(reader.GetOrdinal("EmpresaDireccion")),
            EmpresaTelefono = reader.IsDBNull(reader.GetOrdinal("EmpresaTelefono")) ? null : reader.GetString(reader.GetOrdinal("EmpresaTelefono")),
            EmpresaEmail = reader.IsDBNull(reader.GetOrdinal("EmpresaEmail")) ? null : reader.GetString(reader.GetOrdinal("EmpresaEmail")),
            EmpresaLogo = reader.IsDBNull(reader.GetOrdinal("EmpresaLogo")) ? null : reader.GetString(reader.GetOrdinal("EmpresaLogo"))
        };
    }
}
