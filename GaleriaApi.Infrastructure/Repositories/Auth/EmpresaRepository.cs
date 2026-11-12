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

    public EmpresaRepository(IConfiguration configuration) : base(configuration)
    {
    }

    public async Task<List<Empresa>> ListarActivasAsync()
    {
        var empresas = new List<Empresa>();

        using var connection = CreateConnection();
        using var command = CreateCommand(connection, "dbo.sp_Empresa_ListarActivas");

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            empresas.Add(MapEmpresaFromReader(reader));
        }

        return empresas;
    }

    public async Task<List<Empresa>> ListarPorUsuarioAsync(int usuarioId)
    {
        var empresas = new List<Empresa>();

        using var connection = CreateConnection();
        using var command = CreateCommand(connection, "dbo.sp_Empresa_ListarPorUsuario");

        AddParameter(command, "@UsuarioId", usuarioId);

        await connection.OpenAsync();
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
            FechaModificacion = reader.IsDBNull(reader.GetOrdinal("FechaModificacion")) ? null : reader.GetDateTime(reader.GetOrdinal("FechaModificacion"))
        };
    }
}
