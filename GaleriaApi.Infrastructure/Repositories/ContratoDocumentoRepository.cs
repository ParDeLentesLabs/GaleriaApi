using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System.Text.Json;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class ContratoDocumentoRepository : BaseRepository, IContratoDocumentoRepository
{
    public ContratoDocumentoRepository(IConfiguration configuration) : base(configuration) { }

    public async Task<ContratoData?> ObtenerDatosContratoAsync(int empresaId, int padronId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT
                pa.PadronId,
                LTRIM(RTRIM(pa.Puesto))                           AS Puesto,
                ISNULL(i.Nombre, pa.Nombre)                       AS Nombre,
                -- Si el contrato no tiene el documento o el domicilio, se toman de la ficha del inquilino.
                COALESCE(NULLIF(LTRIM(RTRIM(pa.Dni)), ''), NULLIF(LTRIM(RTRIM(i.Dni)), '')) AS Dni,
                COALESCE(NULLIF(LTRIM(RTRIM(pa.Ruc)), ''), NULLIF(LTRIM(RTRIM(i.Ruc)), '')) AS Ruc,
                COALESCE(NULLIF(LTRIM(RTRIM(i.Direccion)), ''), NULLIF(LTRIM(RTRIM(pa.Direccion)), '')) AS Direccion,
                pa.Metraje,
                pa.PagoMensual,
                pa.NumeroMeses,
                pa.FechaInicio,
                pa.FechaFin,
                pa.Moneda,
                pa.Upe,
                ISNULL(pi.Nombre, pa.PisoTexto)                   AS PisoNombre,
                -- La parte que contrata es la persona/razón social (p. ej. el titular del RUC),
                -- no el nombre comercial de la galería.
                ISNULL(NULLIF(LTRIM(RTRIM(e.RazonSocial)), ''), e.NombreComercial) AS ArrendadorNombre,
                e.Ruc                                             AS ArrendadorRuc,
                e.Direccion                                       AS ArrendadorDireccion
            FROM dbo.Padron pa
            LEFT JOIN dbo.Piso     pi ON pi.PisoId     = pa.PisoId
            LEFT JOIN dbo.Inquilino i ON i.InquilinoId = pa.InquilinoId
            JOIN  dbo.Empresa       e ON e.EmpresaId   = pa.EmpresaId
            WHERE pa.PadronId  = @PadronId
              AND pa.EmpresaId = @EmpresaId
              AND ISNULL(pa.BorradoLogico, 0) = 0;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@PadronId",  padronId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;

        return new ContratoData(
            PadronId:             r.GetInt32(r.GetOrdinal("PadronId")),
            Puesto:               r.IsDBNull(r.GetOrdinal("Puesto"))               ? "" : r.GetString(r.GetOrdinal("Puesto")),
            Nombre:               r.IsDBNull(r.GetOrdinal("Nombre"))               ? "" : r.GetString(r.GetOrdinal("Nombre")),
            Dni:                  r.IsDBNull(r.GetOrdinal("Dni"))                  ? null : r.GetString(r.GetOrdinal("Dni")),
            Ruc:                  r.IsDBNull(r.GetOrdinal("Ruc"))                  ? null : r.GetString(r.GetOrdinal("Ruc")),
            Direccion:            r.IsDBNull(r.GetOrdinal("Direccion"))            ? null : r.GetString(r.GetOrdinal("Direccion")),
            Metraje:              r.IsDBNull(r.GetOrdinal("Metraje"))              ? null : r.GetDecimal(r.GetOrdinal("Metraje")),
            PagoMensual:          r.IsDBNull(r.GetOrdinal("PagoMensual"))          ? null : r.GetDecimal(r.GetOrdinal("PagoMensual")),
            NumeroMeses:          r.IsDBNull(r.GetOrdinal("NumeroMeses"))          ? null : r.GetDecimal(r.GetOrdinal("NumeroMeses")),
            FechaInicio:          r.IsDBNull(r.GetOrdinal("FechaInicio"))          ? null : r.GetDateTime(r.GetOrdinal("FechaInicio")),
            FechaFin:             r.IsDBNull(r.GetOrdinal("FechaFin"))             ? null : r.GetDateTime(r.GetOrdinal("FechaFin")),
            Moneda:               r.IsDBNull(r.GetOrdinal("Moneda"))               ? null : r.GetString(r.GetOrdinal("Moneda")),
            Upe:                  r.IsDBNull(r.GetOrdinal("Upe"))                  ? null : r.GetString(r.GetOrdinal("Upe")),
            PisoNombre:           r.IsDBNull(r.GetOrdinal("PisoNombre"))           ? null : r.GetString(r.GetOrdinal("PisoNombre")),
            ArrendadorNombre:     r.IsDBNull(r.GetOrdinal("ArrendadorNombre"))     ? "" : r.GetString(r.GetOrdinal("ArrendadorNombre")),
            ArrendadorRuc:        r.IsDBNull(r.GetOrdinal("ArrendadorRuc"))        ? null : r.GetString(r.GetOrdinal("ArrendadorRuc")),
            ArrendadorDireccion:  r.IsDBNull(r.GetOrdinal("ArrendadorDireccion")) ? null : r.GetString(r.GetOrdinal("ArrendadorDireccion"))
        );
    }

    public async Task<PlantillaContrato?> ObtenerPlantillaAsync(int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT Id, EmpresaId, Clausulas, FechaModificacion, ModificadoPor
            FROM dbo.PlantillaContrato
            WHERE EmpresaId = @EmpresaId;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;

        var clausulasJson = r.GetString(r.GetOrdinal("Clausulas"));
        var clausulas = JsonSerializer.Deserialize<List<ClausulaContrato>>(clausulasJson) ?? [];

        return new PlantillaContrato
        {
            Id                = r.GetInt32(r.GetOrdinal("Id")),
            EmpresaId         = r.GetInt32(r.GetOrdinal("EmpresaId")),
            Clausulas         = clausulas,
            FechaModificacion = r.GetDateTime(r.GetOrdinal("FechaModificacion")),
            ModificadoPor     = r.IsDBNull(r.GetOrdinal("ModificadoPor")) ? null : r.GetString(r.GetOrdinal("ModificadoPor")),
        };
    }

    public async Task GuardarPlantillaAsync(int empresaId, List<ClausulaContrato> clausulas, string? usuario, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(clausulas);
        const string sql = """
            MERGE dbo.PlantillaContrato AS tgt
            USING (SELECT @EmpresaId AS EmpresaId) AS src ON tgt.EmpresaId = src.EmpresaId
            WHEN MATCHED THEN
                UPDATE SET Clausulas = @Clausulas, FechaModificacion = SYSUTCDATETIME(), ModificadoPor = @Usuario
            WHEN NOT MATCHED THEN
                INSERT (EmpresaId, Clausulas, FechaModificacion, ModificadoPor)
                VALUES (@EmpresaId, @Clausulas, SYSUTCDATETIME(), @Usuario);
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Clausulas",  json);
        cmd.Parameters.AddWithValue("@Usuario",    (object?)usuario ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task RegistrarDescargaAsync(int empresaId, int padronId, string tipoArchivo, string? usuario, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO dbo.ContratoDescarga (EmpresaId, PadronId, TipoArchivo, FechaDescarga, Usuario)
            VALUES (@EmpresaId, @PadronId, @TipoArchivo, SYSUTCDATETIME(), @Usuario);
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId",  empresaId);
        cmd.Parameters.AddWithValue("@PadronId",   padronId);
        cmd.Parameters.AddWithValue("@TipoArchivo", tipoArchivo);
        cmd.Parameters.AddWithValue("@Usuario",    (object?)usuario ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<List<ContratoDescarga>> ListarDescargasAsync(int empresaId, int padronId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT Id, EmpresaId, PadronId, TipoArchivo, FechaDescarga, Usuario
            FROM dbo.ContratoDescarga
            WHERE EmpresaId = @EmpresaId AND PadronId = @PadronId
            ORDER BY FechaDescarga DESC;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@PadronId",  padronId);

        var result = new List<ContratoDescarga>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            result.Add(new ContratoDescarga
            {
                Id            = r.GetInt32(r.GetOrdinal("Id")),
                EmpresaId     = r.GetInt32(r.GetOrdinal("EmpresaId")),
                PadronId      = r.GetInt32(r.GetOrdinal("PadronId")),
                TipoArchivo   = r.GetString(r.GetOrdinal("TipoArchivo")),
                FechaDescarga = r.GetDateTime(r.GetOrdinal("FechaDescarga")),
                Usuario       = r.IsDBNull(r.GetOrdinal("Usuario")) ? null : r.GetString(r.GetOrdinal("Usuario")),
            });
        }
        return result;
    }
}
