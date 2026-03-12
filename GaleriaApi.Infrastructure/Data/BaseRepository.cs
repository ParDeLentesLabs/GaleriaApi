using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Data;

public abstract class BaseRepository
{
    private readonly string _connectionString;

    protected BaseRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found");
    }

    protected SqlConnection CreateConnection()
    {
        return new SqlConnection(_connectionString);
    }

    protected SqlCommand CreateCommand(SqlConnection connection, string storedProcedure)
    {
        return new SqlCommand(storedProcedure, connection)
        {
            CommandType = System.Data.CommandType.StoredProcedure
        };
    }

    protected void AddParameter(SqlCommand command, string parameterName, object? value)
    {
        command.Parameters.AddWithValue(parameterName, value ?? DBNull.Value);
    }
}
