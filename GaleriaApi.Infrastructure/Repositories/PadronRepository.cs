using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class PadronRepository : BaseRepository, IPadronRepository
{
    public PadronRepository(IConfiguration configuration) : base(configuration)
    {
    }

    public async Task<IReadOnlyList<Padron>> ListarPorEmpresaAsync(int empresaId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                p.PadronId,
                p.EmpresaId,
                p.Puesto,
                p.Reg,
                p.PisoId,
                COALESCE(p.PisoTexto, piso.Nombre) AS PisoNombre,
                p.Nombre,
                p.Situacion,
                p.Ruc,
                p.Dni,
                p.RepresentanteLegal,
                p.Telefono,
                p.CancelaAlquiler,
                p.CancelaMantenimiento,
                p.Upe,
                p.Activo
            FROM dbo.Padron p
            LEFT JOIN dbo.Piso piso ON piso.PisoId = p.PisoId
            WHERE p.EmpresaId = @EmpresaId
            ORDER BY p.Puesto, p.Reg;
            """;

        var items = new List<Padron>();

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(Map(reader));
        }

        return items;
    }

    private static Padron Map(SqlDataReader reader)
    {
        return new Padron
        {
            PadronId = reader.GetInt32(reader.GetOrdinal("PadronId")),
            EmpresaId = reader.GetInt32(reader.GetOrdinal("EmpresaId")),
            Puesto = reader.GetString(reader.GetOrdinal("Puesto")),
            Reg = reader.IsDBNull(reader.GetOrdinal("Reg")) ? null : reader.GetInt32(reader.GetOrdinal("Reg")),
            PisoId = reader.IsDBNull(reader.GetOrdinal("PisoId")) ? null : reader.GetInt32(reader.GetOrdinal("PisoId")),
            PisoNombre = reader.IsDBNull(reader.GetOrdinal("PisoNombre")) ? null : reader.GetString(reader.GetOrdinal("PisoNombre")),
            Nombre = reader.GetString(reader.GetOrdinal("Nombre")),
            Situacion = reader.IsDBNull(reader.GetOrdinal("Situacion")) ? null : reader.GetString(reader.GetOrdinal("Situacion")),
            Ruc = reader.IsDBNull(reader.GetOrdinal("Ruc")) ? null : reader.GetString(reader.GetOrdinal("Ruc")),
            Dni = reader.IsDBNull(reader.GetOrdinal("Dni")) ? null : reader.GetString(reader.GetOrdinal("Dni")),
            RepresentanteLegal = reader.IsDBNull(reader.GetOrdinal("RepresentanteLegal")) ? null : reader.GetString(reader.GetOrdinal("RepresentanteLegal")),
            Telefono = reader.IsDBNull(reader.GetOrdinal("Telefono")) ? null : reader.GetString(reader.GetOrdinal("Telefono")),
            CancelaAlquiler = reader.IsDBNull(reader.GetOrdinal("CancelaAlquiler")) ? null : reader.GetString(reader.GetOrdinal("CancelaAlquiler")),
            CancelaMantenimiento = reader.IsDBNull(reader.GetOrdinal("CancelaMantenimiento")) ? null : reader.GetString(reader.GetOrdinal("CancelaMantenimiento")),
            Upe = reader.IsDBNull(reader.GetOrdinal("Upe")) ? null : reader.GetString(reader.GetOrdinal("Upe")),
            Activo = reader.GetBoolean(reader.GetOrdinal("Activo"))
        };
    }
}
