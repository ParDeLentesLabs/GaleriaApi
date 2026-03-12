using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories.Auth;

public sealed class EmpresaRepository : BaseRepository, IEmpresaRepository
{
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
