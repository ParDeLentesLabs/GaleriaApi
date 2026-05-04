using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class InquilinoRepository : IInquilinoRepository
{
    private readonly string _connectionString;

    public InquilinoRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("La cadena de conexion 'DefaultConnection' no esta configurada.");
    }

    public async Task<IReadOnlyList<Inquilino>> ListarPorEmpresaAsync(int empresaId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT InquilinoId, EmpresaId, Nombre, Situacion, Ruc, Dni,
                   RepresentanteLegal, Telefono, Celular, Fax, Direccion,
                   Activo, Observaciones, FechaCreacion, FechaModificacion
            FROM dbo.Inquilino
            WHERE EmpresaId = @EmpresaId
            ORDER BY Nombre;
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        return await ReadListAsync(command, cancellationToken);
    }

    public async Task<Inquilino?> ObtenerPorIdAsync(int inquilinoId, int empresaId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT InquilinoId, EmpresaId, Nombre, Situacion, Ruc, Dni,
                   RepresentanteLegal, Telefono, Celular, Fax, Direccion,
                   Activo, Observaciones, FechaCreacion, FechaModificacion
            FROM dbo.Inquilino
            WHERE InquilinoId = @InquilinoId AND EmpresaId = @EmpresaId;
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@InquilinoId", inquilinoId);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (await reader.ReadAsync(cancellationToken))
            return MapRow(reader);

        return null;
    }

    public async Task<int> CrearAsync(int empresaId, Inquilino inquilino, CancellationToken cancellationToken = default)
    {
        const string sql = """
            INSERT INTO dbo.Inquilino
                (EmpresaId, Nombre, Situacion, Ruc, Dni, RepresentanteLegal,
                 Telefono, Celular, Fax, Direccion, Activo, Observaciones, FechaCreacion)
            OUTPUT INSERTED.InquilinoId
            VALUES
                (@EmpresaId, @Nombre, @Situacion, @Ruc, @Dni, @RepresentanteLegal,
                 @Telefono, @Celular, @Fax, @Direccion, @Activo, @Observaciones, SYSUTCDATETIME());
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        AddParams(command, empresaId, inquilino);

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(result);
    }

    public async Task<bool> ActualizarAsync(int empresaId, int inquilinoId, Inquilino inquilino, CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE dbo.Inquilino
            SET Nombre             = @Nombre,
                Situacion          = @Situacion,
                Ruc                = @Ruc,
                Dni                = @Dni,
                RepresentanteLegal = @RepresentanteLegal,
                Telefono           = @Telefono,
                Celular            = @Celular,
                Fax                = @Fax,
                Direccion          = @Direccion,
                Activo             = @Activo,
                Observaciones      = @Observaciones,
                FechaModificacion  = SYSUTCDATETIME()
            WHERE InquilinoId = @InquilinoId AND EmpresaId = @EmpresaId;
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@InquilinoId", inquilinoId);
        AddParams(command, empresaId, inquilino);

        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task<bool> EliminarAsync(int empresaId, int inquilinoId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            DELETE FROM dbo.Inquilino
            WHERE InquilinoId = @InquilinoId AND EmpresaId = @EmpresaId;
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@InquilinoId", inquilinoId);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);

        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    private static void AddParams(SqlCommand cmd, int empresaId, Inquilino i)
    {
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Nombre", i.Nombre);
        cmd.Parameters.AddWithValue("@Situacion", (object?)i.Situacion ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Ruc", (object?)i.Ruc ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Dni", (object?)i.Dni ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@RepresentanteLegal", (object?)i.RepresentanteLegal ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Telefono", (object?)i.Telefono ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Celular", (object?)i.Celular ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Fax", (object?)i.Fax ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Direccion", (object?)i.Direccion ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Activo", i.Activo);
        cmd.Parameters.AddWithValue("@Observaciones", (object?)i.Observaciones ?? DBNull.Value);
    }

    private static async Task<IReadOnlyList<Inquilino>> ReadListAsync(SqlCommand command, CancellationToken cancellationToken)
    {
        var list = new List<Inquilino>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            list.Add(MapRow(reader));
        return list;
    }

    private static Inquilino MapRow(SqlDataReader r) => new()
    {
        InquilinoId = r.GetInt32(r.GetOrdinal("InquilinoId")),
        EmpresaId = r.GetInt32(r.GetOrdinal("EmpresaId")),
        Nombre = r.GetString(r.GetOrdinal("Nombre")),
        Situacion = r.IsDBNull(r.GetOrdinal("Situacion")) ? null : r.GetString(r.GetOrdinal("Situacion")),
        Ruc = r.IsDBNull(r.GetOrdinal("Ruc")) ? null : r.GetString(r.GetOrdinal("Ruc")),
        Dni = r.IsDBNull(r.GetOrdinal("Dni")) ? null : r.GetString(r.GetOrdinal("Dni")),
        RepresentanteLegal = r.IsDBNull(r.GetOrdinal("RepresentanteLegal")) ? null : r.GetString(r.GetOrdinal("RepresentanteLegal")),
        Telefono = r.IsDBNull(r.GetOrdinal("Telefono")) ? null : r.GetString(r.GetOrdinal("Telefono")),
        Celular = r.IsDBNull(r.GetOrdinal("Celular")) ? null : r.GetString(r.GetOrdinal("Celular")),
        Fax = r.IsDBNull(r.GetOrdinal("Fax")) ? null : r.GetString(r.GetOrdinal("Fax")),
        Direccion = r.IsDBNull(r.GetOrdinal("Direccion")) ? null : r.GetString(r.GetOrdinal("Direccion")),
        Activo = r.GetString(r.GetOrdinal("Activo")),
        Observaciones = r.IsDBNull(r.GetOrdinal("Observaciones")) ? null : r.GetString(r.GetOrdinal("Observaciones")),
        FechaCreacion = r.GetDateTime(r.GetOrdinal("FechaCreacion")),
        FechaModificacion = r.IsDBNull(r.GetOrdinal("FechaModificacion")) ? null : r.GetDateTime(r.GetOrdinal("FechaModificacion")),
    };
}
