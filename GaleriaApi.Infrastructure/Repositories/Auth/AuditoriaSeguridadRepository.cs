using System.Data;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories.Auth;

public sealed class AuditoriaSeguridadRepository : BaseRepository, IAuditoriaSeguridadRepository
{
    public AuditoriaSeguridadRepository(IConfiguration configuration) : base(configuration)
    {
    }

    public async Task RegistrarAsync(int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle)
    {
        using var connection = CreateConnection();
        using var command = new SqlCommand(
            @"INSERT INTO dbo.AuditoriaSeguridad
                (ActorUsuarioId, Accion, Entidad, EntidadId, Detalle, FechaUtc)
              VALUES
                (@ActorUsuarioId, @Accion, @Entidad, @EntidadId, @Detalle, SYSUTCDATETIME());",
            connection)
        {
            CommandType = CommandType.Text
        };

        command.Parameters.AddWithValue("@ActorUsuarioId", (object?)actorUsuarioId ?? DBNull.Value);
        command.Parameters.AddWithValue("@Accion", accion);
        command.Parameters.AddWithValue("@Entidad", entidad);
        command.Parameters.AddWithValue("@EntidadId", (object?)entidadId ?? DBNull.Value);
        command.Parameters.AddWithValue("@Detalle", (object?)detalle ?? DBNull.Value);

        await connection.OpenAsync();
        await command.ExecuteNonQueryAsync();
    }

    public async Task<List<(long id, int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle, DateTime fechaUtc)>>
        ListarAsync(int? actorUsuarioId = null, string? accion = null, DateTime? desdeUtc = null, DateTime? hastaUtc = null, int take = 100)
    {
        var items = new List<(long id, int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle, DateTime fechaUtc)>();

        // Defensive cap to avoid accidental heavy reads.
        if (take <= 0) take = 100;
        if (take > 500) take = 500;

        using var connection = CreateConnection();
        using var command = new SqlCommand(
            @"SELECT TOP (@Take)
                    AuditoriaSeguridadId,
                    ActorUsuarioId,
                    Accion,
                    Entidad,
                    EntidadId,
                    Detalle,
                    FechaUtc
              FROM dbo.AuditoriaSeguridad
              WHERE (@ActorUsuarioId IS NULL OR ActorUsuarioId = @ActorUsuarioId)
                AND (@Accion IS NULL OR Accion = @Accion)
                AND (@DesdeUtc IS NULL OR FechaUtc >= @DesdeUtc)
                AND (@HastaUtc IS NULL OR FechaUtc <= @HastaUtc)
              ORDER BY FechaUtc DESC, AuditoriaSeguridadId DESC;",
            connection)
        {
            CommandType = CommandType.Text
        };

        command.Parameters.AddWithValue("@Take", take);
        command.Parameters.AddWithValue("@ActorUsuarioId", (object?)actorUsuarioId ?? DBNull.Value);
        command.Parameters.AddWithValue("@Accion", (object?)accion ?? DBNull.Value);
        command.Parameters.AddWithValue("@DesdeUtc", (object?)desdeUtc ?? DBNull.Value);
        command.Parameters.AddWithValue("@HastaUtc", (object?)hastaUtc ?? DBNull.Value);

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            items.Add((
                id: reader.GetInt64(reader.GetOrdinal("AuditoriaSeguridadId")),
                actorUsuarioId: reader.IsDBNull(reader.GetOrdinal("ActorUsuarioId")) ? null : reader.GetInt32(reader.GetOrdinal("ActorUsuarioId")),
                accion: reader.GetString(reader.GetOrdinal("Accion")),
                entidad: reader.GetString(reader.GetOrdinal("Entidad")),
                entidadId: reader.IsDBNull(reader.GetOrdinal("EntidadId")) ? null : reader.GetString(reader.GetOrdinal("EntidadId")),
                detalle: reader.IsDBNull(reader.GetOrdinal("Detalle")) ? null : reader.GetString(reader.GetOrdinal("Detalle")),
                fechaUtc: reader.GetDateTime(reader.GetOrdinal("FechaUtc"))));
        }

        return items;
    }

    public async Task<List<(long id, int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle, DateTime fechaUtc)>>
        ListarDeEntidadAsync(string entidad, string entidadId, int take = 100)
    {
        var items = new List<(long id, int? actorUsuarioId, string accion, string entidad, string? entidadId, string? detalle, DateTime fechaUtc)>();
        take = Math.Clamp(take, 1, 500);

        using var connection = CreateConnection();
        using var command = new SqlCommand(
            @"SELECT TOP (@Take) AuditoriaSeguridadId, ActorUsuarioId, Accion, Entidad, EntidadId, Detalle, FechaUtc
              FROM dbo.AuditoriaSeguridad
              WHERE Entidad = @Entidad AND EntidadId = @EntidadId
                AND Accion LIKE 'ACCESOS.%' -- solo cambios de accesos: los ingresos (con su IP) no van aquí
              ORDER BY FechaUtc DESC, AuditoriaSeguridadId DESC;",
            connection);
        command.Parameters.AddWithValue("@Take", take);
        command.Parameters.AddWithValue("@Entidad", entidad);
        command.Parameters.AddWithValue("@EntidadId", entidadId);

        await connection.OpenAsync();
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add((
                id: reader.GetInt64(0),
                actorUsuarioId: reader.IsDBNull(1) ? null : reader.GetInt32(1),
                accion: reader.GetString(2),
                entidad: reader.GetString(3),
                entidadId: reader.IsDBNull(4) ? null : reader.GetString(4),
                detalle: reader.IsDBNull(5) ? null : reader.GetString(5),
                fechaUtc: reader.GetDateTime(6)));
        }

        return items;
    }
}
