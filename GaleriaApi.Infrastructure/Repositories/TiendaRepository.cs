using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class TiendaRepository : ITiendaRepository
{
    private readonly string _connectionString;

    public TiendaRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("La cadena de conexion 'DefaultConnection' no esta configurada.");
    }

    public async Task<IReadOnlyList<Tienda>> GetAllAsync(int empresaId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                EmpresaId AS Id,
                NombreComercial,
                Activo AS Activa
            FROM dbo.Empresa
            WHERE EmpresaId = @EmpresaId
            ORDER BY EmpresaId;
            """;

        var tiendas = new List<Tienda>();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            tiendas.Add(new Tienda
            {
                Id = reader.GetInt32(reader.GetOrdinal("Id")),
                NombreComercial = reader.GetString(reader.GetOrdinal("NombreComercial")),
                Activa = reader.GetBoolean(reader.GetOrdinal("Activa"))
            });
        }

        return tiendas;
    }
}
