using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class ConfiguracionGaleriaRepository : IConfiguracionGaleriaRepository
{
    private readonly string _connectionString;

    public ConfiguracionGaleriaRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("La cadena de conexion 'DefaultConnection' no esta configurada.");
    }

    public async Task<ConfiguracionGaleria?> ObtenerPorEmpresaAsync(int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT ConfiguracionId, EmpresaId, DocTiposImagenPermitidos, DocMaxImagenes, DocMaxPDFs,
                   DocTamanioMaximoMB, RazonSocial, Ruc, Direccion, Telefono, Email,
                   MonedaDefecto, TasaMoraDiaria, DiasGraciaVencimiento, PrefixRecibo,
                   FechaActualizacion, ActualizadoPor
            FROM dbo.ConfiguracionGaleria
            WHERE EmpresaId = @EmpresaId;
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);

        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? MapRow(reader) : null;
    }

    public async Task UpsertAsync(ConfiguracionGaleria config, CancellationToken ct = default)
    {
        const string sql = """
            IF EXISTS (SELECT 1 FROM dbo.ConfiguracionGaleria WHERE EmpresaId = @EmpresaId)
                UPDATE dbo.ConfiguracionGaleria
                SET DocTiposImagenPermitidos = @DocTiposImagenPermitidos,
                    DocMaxImagenes           = @DocMaxImagenes,
                    DocMaxPDFs               = @DocMaxPDFs,
                    DocTamanioMaximoMB       = @DocTamanioMaximoMB,
                    RazonSocial              = @RazonSocial,
                    Ruc                      = @Ruc,
                    Direccion                = @Direccion,
                    Telefono                 = @Telefono,
                    Email                    = @Email,
                    MonedaDefecto            = @MonedaDefecto,
                    TasaMoraDiaria           = @TasaMoraDiaria,
                    DiasGraciaVencimiento    = @DiasGraciaVencimiento,
                    PrefixRecibo             = @PrefixRecibo,
                    FechaActualizacion       = @FechaActualizacion,
                    ActualizadoPor           = @ActualizadoPor
                WHERE EmpresaId = @EmpresaId
            ELSE
                INSERT INTO dbo.ConfiguracionGaleria
                    (EmpresaId, DocTiposImagenPermitidos, DocMaxImagenes, DocMaxPDFs, DocTamanioMaximoMB,
                     RazonSocial, Ruc, Direccion, Telefono, Email, MonedaDefecto, TasaMoraDiaria,
                     DiasGraciaVencimiento, PrefixRecibo, FechaActualizacion, ActualizadoPor)
                VALUES
                    (@EmpresaId, @DocTiposImagenPermitidos, @DocMaxImagenes, @DocMaxPDFs, @DocTamanioMaximoMB,
                     @RazonSocial, @Ruc, @Direccion, @Telefono, @Email, @MonedaDefecto, @TasaMoraDiaria,
                     @DiasGraciaVencimiento, @PrefixRecibo, @FechaActualizacion, @ActualizadoPor);
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        AddParameters(command, config);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static void AddParameters(SqlCommand cmd, ConfiguracionGaleria c)
    {
        cmd.Parameters.AddWithValue("@EmpresaId",               c.EmpresaId);
        cmd.Parameters.AddWithValue("@DocTiposImagenPermitidos", c.DocTiposImagenPermitidos);
        cmd.Parameters.AddWithValue("@DocMaxImagenes",           c.DocMaxImagenes);
        cmd.Parameters.AddWithValue("@DocMaxPDFs",               c.DocMaxPDFs);
        cmd.Parameters.AddWithValue("@DocTamanioMaximoMB",       c.DocTamanioMaximoMB);
        cmd.Parameters.AddWithValue("@RazonSocial",              (object?)c.RazonSocial           ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Ruc",                      (object?)c.Ruc                   ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Direccion",                (object?)c.Direccion             ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Telefono",                 (object?)c.Telefono              ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Email",                    (object?)c.Email                 ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@MonedaDefecto",            c.MonedaDefecto);
        cmd.Parameters.AddWithValue("@TasaMoraDiaria",           (object?)c.TasaMoraDiaria        ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@DiasGraciaVencimiento",    c.DiasGraciaVencimiento);
        cmd.Parameters.AddWithValue("@PrefixRecibo",             c.PrefixRecibo);
        cmd.Parameters.AddWithValue("@FechaActualizacion",       c.FechaActualizacion);
        cmd.Parameters.AddWithValue("@ActualizadoPor",           (object?)c.ActualizadoPor        ?? DBNull.Value);
    }

    private static ConfiguracionGaleria MapRow(SqlDataReader r) => new()
    {
        ConfiguracionId         = r.GetInt32(r.GetOrdinal("ConfiguracionId")),
        EmpresaId               = r.GetInt32(r.GetOrdinal("EmpresaId")),
        DocTiposImagenPermitidos = r.GetString(r.GetOrdinal("DocTiposImagenPermitidos")),
        DocMaxImagenes          = r.GetInt32(r.GetOrdinal("DocMaxImagenes")),
        DocMaxPDFs              = r.GetInt32(r.GetOrdinal("DocMaxPDFs")),
        DocTamanioMaximoMB      = r.GetInt32(r.GetOrdinal("DocTamanioMaximoMB")),
        RazonSocial             = r.IsDBNull(r.GetOrdinal("RazonSocial"))          ? null : r.GetString(r.GetOrdinal("RazonSocial")),
        Ruc                     = r.IsDBNull(r.GetOrdinal("Ruc"))                  ? null : r.GetString(r.GetOrdinal("Ruc")),
        Direccion               = r.IsDBNull(r.GetOrdinal("Direccion"))            ? null : r.GetString(r.GetOrdinal("Direccion")),
        Telefono                = r.IsDBNull(r.GetOrdinal("Telefono"))             ? null : r.GetString(r.GetOrdinal("Telefono")),
        Email                   = r.IsDBNull(r.GetOrdinal("Email"))                ? null : r.GetString(r.GetOrdinal("Email")),
        MonedaDefecto           = r.GetString(r.GetOrdinal("MonedaDefecto")),
        TasaMoraDiaria          = r.IsDBNull(r.GetOrdinal("TasaMoraDiaria"))       ? null : r.GetDecimal(r.GetOrdinal("TasaMoraDiaria")),
        DiasGraciaVencimiento   = r.GetInt32(r.GetOrdinal("DiasGraciaVencimiento")),
        PrefixRecibo            = r.GetString(r.GetOrdinal("PrefixRecibo")),
        FechaActualizacion      = r.GetDateTime(r.GetOrdinal("FechaActualizacion")),
        ActualizadoPor          = r.IsDBNull(r.GetOrdinal("ActualizadoPor"))       ? null : r.GetInt32(r.GetOrdinal("ActualizadoPor")),
    };
}
