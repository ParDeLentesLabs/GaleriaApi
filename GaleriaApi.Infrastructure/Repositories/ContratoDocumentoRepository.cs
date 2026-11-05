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

    // ── versiones de la plantilla (migración 041) ────────────────────────────────

    private async Task<SqlConnection> AbrirAsync(CancellationToken ct)
    {
        var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await EsquemaFase2.AsegurarAsync(conn, ct);
        return conn;
    }

    private static string? Texto(SqlDataReader r, string col) { var i = r.GetOrdinal(col); return r.IsDBNull(i) ? null : r.GetString(i); }
    private static int? Entero(SqlDataReader r, string col) { var i = r.GetOrdinal(col); return r.IsDBNull(i) ? null : r.GetInt32(i); }

    private static PlantillaContratoVersion LeerVersion(SqlDataReader r, bool conClausulas)
    {
        var v = new PlantillaContratoVersion
        {
            Id            = r.GetInt32(r.GetOrdinal("PlantillaContratoVersionId")),
            EmpresaId     = r.GetInt32(r.GetOrdinal("EmpresaId")),
            Version       = r.GetInt32(r.GetOrdinal("Version")),
            Usuario       = r.IsDBNull(r.GetOrdinal("Usuario")) ? null : r.GetString(r.GetOrdinal("Usuario")),
            FechaRegistro = r.GetDateTime(r.GetOrdinal("FechaRegistro")),
            UsuarioId     = Entero(r, "UsuarioId"),
            Rol           = Texto(r, "Rol"),
            Ip            = Texto(r, "Ip"),
            Navegador     = Texto(r, "Navegador"),
            EquipoNombre  = Texto(r, "EquipoNombre"),
            EquipoId      = Texto(r, "EquipoId"),
        };
        if (conClausulas)
            v.Clausulas = JsonSerializer.Deserialize<List<ClausulaContrato>>(r.GetString(r.GetOrdinal("Clausulas"))) ?? [];
        return v;
    }

    public async Task<PlantillaContratoVersion?> ObtenerVersionVigenteAsync(int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT TOP (1) PlantillaContratoVersionId, EmpresaId, Version, Clausulas, Usuario, FechaRegistro,
                   UsuarioId, Rol, Ip, Navegador, EquipoNombre, EquipoId
            FROM dbo.PlantillaContratoVersion
            WHERE EmpresaId = @EmpresaId
            ORDER BY Version DESC;
            """;
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? LeerVersion(r, true) : null;
    }

    public async Task<PlantillaContratoVersion?> ObtenerVersionAsync(int empresaId, int version, CancellationToken ct = default)
    {
        const string sql = """
            SELECT PlantillaContratoVersionId, EmpresaId, Version, Clausulas, Usuario, FechaRegistro,
                   UsuarioId, Rol, Ip, Navegador, EquipoNombre, EquipoId
            FROM dbo.PlantillaContratoVersion
            WHERE EmpresaId = @EmpresaId AND Version = @Version;
            """;
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Version", version);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? LeerVersion(r, true) : null;
    }

    public async Task<IReadOnlyList<PlantillaContratoVersion>> ListarVersionesAsync(int empresaId, CancellationToken ct = default)
    {
        // Se cuentan los contratos vivos (sin borrado lógico): uno anulado sigue contando, porque se sigue imprimiendo con
        // su versión.
        const string sql = """
            SELECT v.PlantillaContratoVersionId, v.EmpresaId, v.Version, v.Usuario, v.FechaRegistro,
                   v.UsuarioId, v.Rol, v.Ip, v.Navegador, v.EquipoNombre, v.EquipoId,
                   (SELECT COUNT(1)
                    FROM dbo.ContratoPlantilla cp
                    JOIN dbo.Padron pa ON pa.PadronId = cp.PadronId AND pa.EmpresaId = cp.EmpresaId
                    WHERE cp.PlantillaContratoVersionId = v.PlantillaContratoVersionId
                      AND ISNULL(pa.BorradoLogico, 0) = 0) AS Contratos
            FROM dbo.PlantillaContratoVersion v
            WHERE v.EmpresaId = @EmpresaId
            ORDER BY v.Version DESC;
            """;
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        var lista = new List<PlantillaContratoVersion>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var v = LeerVersion(r, false);
            v.Contratos = r.GetInt32(r.GetOrdinal("Contratos"));
            lista.Add(v);
        }
        return lista;
    }

    public async Task<PlantillaContratoVersion> GuardarVersionAsync(
        int empresaId, List<ClausulaContrato> clausulas, AutoriaCambio autoria, bool soloSiNoHay, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(clausulas);
        var usuario = autoria.Usuario;
        // Bajo candado de la galería: dos guardados a la vez no sacan el mismo número de versión.
        const string sqlUltima = """
            SELECT TOP (1) PlantillaContratoVersionId, EmpresaId, Version, Clausulas, Usuario, FechaRegistro,
                   UsuarioId, Rol, Ip, Navegador, EquipoNombre, EquipoId
            FROM dbo.PlantillaContratoVersion WITH (UPDLOCK, HOLDLOCK)
            WHERE EmpresaId = @EmpresaId
            ORDER BY Version DESC;
            """;
        const string sqlInsertar = """
            INSERT INTO dbo.PlantillaContratoVersion (EmpresaId, Version, Clausulas, Usuario,
                                                      UsuarioId, Rol, Ip, Navegador, EquipoNombre, EquipoId)
            OUTPUT inserted.PlantillaContratoVersionId, inserted.EmpresaId, inserted.Version, inserted.Clausulas,
                   inserted.Usuario, inserted.FechaRegistro, inserted.UsuarioId, inserted.Rol, inserted.Ip,
                   inserted.Navegador, inserted.EquipoNombre, inserted.EquipoId
            VALUES (@EmpresaId, @Version, @Clausulas, @Usuario, @UsuarioId, @Rol, @Ip, @Navegador, @EquipoNombre, @EquipoId);
            """;
        const string sqlPlantilla = """
            MERGE dbo.PlantillaContrato AS tgt
            USING (SELECT @EmpresaId AS EmpresaId) AS src ON tgt.EmpresaId = src.EmpresaId
            WHEN MATCHED THEN
                UPDATE SET Clausulas = @Clausulas, FechaModificacion = SYSUTCDATETIME(), ModificadoPor = @Usuario
            WHEN NOT MATCHED THEN
                INSERT (EmpresaId, Clausulas, FechaModificacion, ModificadoPor)
                VALUES (@EmpresaId, @Clausulas, SYSUTCDATETIME(), @Usuario);
            """;

        await using var conn = await AbrirAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);

        PlantillaContratoVersion? ultima = null;
        await using (var cmd = new SqlCommand(sqlUltima, conn, tx))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) ultima = LeerVersion(r, true);
        }

        if (ultima is not null && (soloSiNoHay || JsonSerializer.Serialize(ultima.Clausulas) == json))
        {
            await tx.CommitAsync(ct);
            return ultima;
        }

        // Los contratos que todavía no tenían versión se registraron con la que rige hasta ahora: se les fija antes de que
        // la nueva la reemplace, para que no pasen a imprimirse con el texto nuevo.
        if (ultima is not null && !soloSiNoHay)
        {
            const string sqlFijarAnteriores = """
                INSERT INTO dbo.ContratoPlantilla (EmpresaId, PadronId, PlantillaContratoVersionId, Origen)
                SELECT pa.EmpresaId, pa.PadronId, @VersionId, N'ANTERIOR'
                FROM dbo.Padron pa
                WHERE pa.EmpresaId = @EmpresaId
                  AND NOT EXISTS (SELECT 1 FROM dbo.ContratoPlantilla cp WITH (UPDLOCK, HOLDLOCK)
                                  WHERE cp.EmpresaId = pa.EmpresaId AND cp.PadronId = pa.PadronId);
                """;
            await using var cmd = new SqlCommand(sqlFijarAnteriores, conn, tx) { CommandTimeout = 120 };
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@VersionId", ultima.Id);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        PlantillaContratoVersion nueva;
        await using (var cmd = new SqlCommand(sqlInsertar, conn, tx))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@Version", (ultima?.Version ?? 0) + 1);
            cmd.Parameters.AddWithValue("@Clausulas", json);
            cmd.Parameters.AddWithValue("@Usuario", (object?)usuario ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@UsuarioId", (object?)autoria.UsuarioId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Rol", (object?)autoria.Rol ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Ip", (object?)autoria.Ip ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Navegador", (object?)autoria.Navegador ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@EquipoNombre", (object?)autoria.EquipoNombre ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@EquipoId", (object?)autoria.EquipoId ?? DBNull.Value);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            nueva = LeerVersion(r, true);
        }

        if (!soloSiNoHay)
        {
            await using var cmd = new SqlCommand(sqlPlantilla, conn, tx);
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@Clausulas", json);
            cmd.Parameters.AddWithValue("@Usuario", (object?)usuario ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return nueva;
    }

    public async Task<PlantillaDeContrato?> ObtenerPlantillaDeContratoAsync(int empresaId, int padronId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT v.PlantillaContratoVersionId, v.EmpresaId, v.Version, v.Clausulas, v.Usuario, v.FechaRegistro,
                   v.UsuarioId, v.Rol, v.Ip, v.Navegador, v.EquipoNombre, v.EquipoId,
                   cp.Origen, cp.FechaRegistro AS FijadaEl
            FROM dbo.ContratoPlantilla cp
            JOIN dbo.PlantillaContratoVersion v ON v.PlantillaContratoVersionId = cp.PlantillaContratoVersionId
            WHERE cp.EmpresaId = @EmpresaId AND cp.PadronId = @PadronId;
            """;
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@PadronId", padronId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new PlantillaDeContrato(
            LeerVersion(r, true),
            r.GetString(r.GetOrdinal("Origen")),
            r.GetDateTime(r.GetOrdinal("FijadaEl")));
    }

    public async Task FijarPlantillaAsync(int empresaId, int padronId, string origen, CancellationToken ct = default)
    {
        // Solo si el contrato es de la galería y todavía no tiene versión: la que tenga no cambia nunca.
        const string sql = """
            INSERT INTO dbo.ContratoPlantilla (EmpresaId, PadronId, PlantillaContratoVersionId, Origen)
            SELECT TOP (1) @EmpresaId, @PadronId, v.PlantillaContratoVersionId, @Origen
            FROM dbo.PlantillaContratoVersion v
            WHERE v.EmpresaId = @EmpresaId
              AND EXISTS (SELECT 1 FROM dbo.Padron pa WHERE pa.PadronId = @PadronId AND pa.EmpresaId = @EmpresaId)
              AND NOT EXISTS (SELECT 1 FROM dbo.ContratoPlantilla cp WITH (UPDLOCK, HOLDLOCK)
                              WHERE cp.EmpresaId = @EmpresaId AND cp.PadronId = @PadronId)
            ORDER BY v.Version DESC;
            """;
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@PadronId", padronId);
        cmd.Parameters.AddWithValue("@Origen", origen);
        try
        {
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (SqlException ex) when (ex.Number is 2627 or 2601)
        {
            // Otra petición se la fijó en el mismo instante: vale la que quedó.
        }
    }

    // ── contrato firmado (migración 041) ─────────────────────────────────────────

    private const string ColumnasArchivo = """
        a.ContratoArchivoId, a.EmpresaId, a.PadronId, a.ContratoAmpliacionId, am.Numero AS NumeroAdenda,
        a.NombreOriginal, a.ContentType, a.TamanioBytes, a.RutaRelativa, a.Observacion, a.Usuario, a.UsuarioId,
        a.FechaRegistro, a.Quitado, a.QuitadoPor, a.QuitadoEl, a.MotivoQuitado
        """;

    private static ContratoArchivo LeerArchivo(SqlDataReader r)
    {
        string? Texto(string c) => r.IsDBNull(r.GetOrdinal(c)) ? null : r.GetString(r.GetOrdinal(c));
        int? Entero(string c) => r.IsDBNull(r.GetOrdinal(c)) ? null : r.GetInt32(r.GetOrdinal(c));
        return new ContratoArchivo
        {
            Id                   = r.GetInt32(r.GetOrdinal("ContratoArchivoId")),
            EmpresaId            = r.GetInt32(r.GetOrdinal("EmpresaId")),
            PadronId             = r.GetInt32(r.GetOrdinal("PadronId")),
            ContratoAmpliacionId = Entero("ContratoAmpliacionId"),
            NumeroAdenda         = Entero("NumeroAdenda"),
            NombreOriginal       = r.GetString(r.GetOrdinal("NombreOriginal")),
            ContentType          = r.GetString(r.GetOrdinal("ContentType")),
            TamanioBytes         = r.GetInt64(r.GetOrdinal("TamanioBytes")),
            RutaRelativa         = r.GetString(r.GetOrdinal("RutaRelativa")),
            Observacion          = Texto("Observacion"),
            Usuario              = Texto("Usuario"),
            UsuarioId            = Entero("UsuarioId"),
            FechaRegistro        = r.GetDateTime(r.GetOrdinal("FechaRegistro")),
            Quitado              = r.GetBoolean(r.GetOrdinal("Quitado")),
            QuitadoPor           = Texto("QuitadoPor"),
            QuitadoEl            = r.IsDBNull(r.GetOrdinal("QuitadoEl")) ? null : r.GetDateTime(r.GetOrdinal("QuitadoEl")),
            MotivoQuitado        = Texto("MotivoQuitado"),
        };
    }

    public async Task<IReadOnlyList<ContratoArchivo>> ListarArchivosAsync(int empresaId, int padronId, bool incluirQuitados, CancellationToken ct = default)
    {
        const string sql = $"""
            SELECT {ColumnasArchivo}
            FROM dbo.ContratoArchivo a
            LEFT JOIN dbo.ContratoAmpliacion am ON am.ContratoAmpliacionId = a.ContratoAmpliacionId
            WHERE a.EmpresaId = @EmpresaId AND a.PadronId = @PadronId
              AND (@IncluirQuitados = 1 OR a.Quitado = 0)
            ORDER BY a.Quitado, CASE WHEN a.ContratoAmpliacionId IS NULL THEN 0 ELSE 1 END, am.Numero, a.FechaRegistro, a.ContratoArchivoId;
            """;
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@PadronId", padronId);
        cmd.Parameters.AddWithValue("@IncluirQuitados", incluirQuitados);
        var lista = new List<ContratoArchivo>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lista.Add(LeerArchivo(r));
        return lista;
    }

    public async Task<ContratoArchivo?> ObtenerArchivoAsync(int empresaId, int padronId, int archivoId, CancellationToken ct = default)
    {
        const string sql = $"""
            SELECT {ColumnasArchivo}
            FROM dbo.ContratoArchivo a
            LEFT JOIN dbo.ContratoAmpliacion am ON am.ContratoAmpliacionId = a.ContratoAmpliacionId
            WHERE a.EmpresaId = @EmpresaId AND a.PadronId = @PadronId AND a.ContratoArchivoId = @Id;
            """;
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@PadronId", padronId);
        cmd.Parameters.AddWithValue("@Id", archivoId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? LeerArchivo(r) : null;
    }

    public async Task<int> CrearArchivoAsync(ContratoArchivo a, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO dbo.ContratoArchivo
                (EmpresaId, PadronId, ContratoAmpliacionId, NombreOriginal, ContentType, TamanioBytes, RutaRelativa,
                 Observacion, Usuario, UsuarioId)
            OUTPUT inserted.ContratoArchivoId
            VALUES (@EmpresaId, @PadronId, @AmpliacionId, @Nombre, @ContentType, @Tamanio, @Ruta, @Observacion, @Usuario, @UsuarioId);
            """;
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", a.EmpresaId);
        cmd.Parameters.AddWithValue("@PadronId", a.PadronId);
        cmd.Parameters.AddWithValue("@AmpliacionId", (object?)a.ContratoAmpliacionId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Nombre", a.NombreOriginal);
        cmd.Parameters.AddWithValue("@ContentType", a.ContentType);
        cmd.Parameters.AddWithValue("@Tamanio", a.TamanioBytes);
        cmd.Parameters.AddWithValue("@Ruta", a.RutaRelativa);
        cmd.Parameters.AddWithValue("@Observacion", (object?)a.Observacion ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Usuario", (object?)a.Usuario ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@UsuarioId", (object?)a.UsuarioId ?? DBNull.Value);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    public async Task<bool> QuitarArchivoAsync(int empresaId, int padronId, int archivoId, string? usuario, string motivo, CancellationToken ct = default)
    {
        const string sql = """
            UPDATE dbo.ContratoArchivo
            SET Quitado = 1, QuitadoPor = @Usuario, MotivoQuitado = @Motivo,
                QuitadoEl = CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime2(0))
            WHERE EmpresaId = @EmpresaId AND PadronId = @PadronId AND ContratoArchivoId = @Id AND Quitado = 0;
            """;
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@PadronId", padronId);
        cmd.Parameters.AddWithValue("@Id", archivoId);
        cmd.Parameters.AddWithValue("@Usuario", (object?)usuario ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Motivo", motivo);
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }

    public async Task<IReadOnlyDictionary<int, int>> ContarArchivosAsync(int empresaId, IReadOnlyCollection<int> padronIds, CancellationToken ct = default)
    {
        var conteo = new Dictionary<int, int>();
        if (padronIds.Count == 0) return conteo;
        // La lista llega de una página del listado: va como JSON para no armar el SQL con los números.
        const string sql = """
            SELECT a.PadronId, COUNT(1) AS Archivos
            FROM dbo.ContratoArchivo a
            WHERE a.EmpresaId = @EmpresaId AND a.Quitado = 0
              AND a.PadronId IN (SELECT CAST([value] AS int) FROM OPENJSON(@Ids))
            GROUP BY a.PadronId;
            """;
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Ids", JsonSerializer.Serialize(padronIds));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) conteo[r.GetInt32(0)] = r.GetInt32(1);
        return conteo;
    }
}
