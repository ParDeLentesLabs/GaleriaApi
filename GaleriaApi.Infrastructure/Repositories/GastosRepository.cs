using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Services;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class GastosRepository : BaseRepository, IGastosRepository
{
    public GastosRepository(IConfiguration configuration) : base(configuration) { }

    // ── Tipos de documento ────────────────────────────────────────────────────
    public async Task<IReadOnlyList<string>> ObtenerTiposDocumentoAsync(int empresaId, CancellationToken ct = default)
    {
        // Tipos de documento del catalogo (dbo.Comprobante) mas los ya usados en gastos
        // registrados. Sin la segunda parte, una empresa con el catalogo vacio no podia
        // elegir ningun tipo y la pantalla de Gastos quedaba inutilizable.
        const string sql = """
            SELECT Documento FROM (
                SELECT DISTINCT LTRIM(RTRIM(Documento)) AS Documento
                FROM dbo.Comprobante
                WHERE EmpresaId = @EmpresaId
                  AND Documento IS NOT NULL
                  AND LTRIM(RTRIM(Documento)) <> ''
                UNION
                SELECT DISTINCT LTRIM(RTRIM(Documento))
                FROM dbo.Movimiento
                WHERE EmpresaId = @EmpresaId
                  AND UPPER(ISNULL(Op,'')) IN ('E','EC')
                  AND Documento IS NOT NULL
                  AND LTRIM(RTRIM(Documento)) <> ''
            ) x
            ORDER BY Documento;
            """;

        using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);

        var list = new List<string>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            list.Add(reader.GetString(0));
        return list;
    }

    // ── Obtener gasto por documento + recibo ──────────────────────────────────
    public async Task<GastoDto?> ObtenerGastoAsync(int empresaId, string documento, string recibo, CancellationToken ct = default)
    {
        const string sql = """
            SELECT TOP 1
                MovimientoId,
                ISNULL(Documento,'')  AS Documento,
                ISNULL(Recibo,'')     AS Recibo,
                Fecha,
                ISNULL(DNI,'')        AS DNI,
                ISNULL(Afiliado,'')   AS Afiliado,
                ISNULL(Concepto,'')   AS Concepto,
                ISNULL(CCodigo,'')    AS CCodigo,
                ISNULL(Grupo,'')      AS Grupo,
                ISNULL(MontoS, 0)     AS MontoS,
                ISNULL(MontoD, 0)     AS MontoD,
                ISNULL(Moneda,'')     AS Moneda,
                ISNULL(Mes,'')        AS Mes,
                Anno,
                ISNULL(Obs,'')        AS Obs
            FROM dbo.Movimiento
            WHERE EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(Documento))) = UPPER(@Documento)
              AND UPPER(LTRIM(RTRIM(Recibo)))    = UPPER(@Recibo)
              AND UPPER(LTRIM(RTRIM(Op)))        = 'E'
            """;

        using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Documento",  documento);
        cmd.Parameters.AddWithValue("@Recibo",     recibo);

        using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;

        return MapRow(r);
    }

    // ── Buscar afiliado (proveedor) por DNI ───────────────────────────────────
    public async Task<string?> ObtenerAfiliadoPorDniAsync(int empresaId, string dni, CancellationToken ct = default)
    {
        const string sql = """
            SELECT TOP 1 ISNULL(Afiliado,'')
            FROM dbo.Movimiento
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(DNI)) = @DNI
              AND Afiliado IS NOT NULL
              AND LTRIM(RTRIM(Afiliado)) <> ''
            ORDER BY FechaCreacion DESC
            """;

        using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@DNI",       dni);

        var result = await cmd.ExecuteScalarAsync(ct);
        return result is string s && !string.IsNullOrWhiteSpace(s) ? s : null;
    }

    // ── Grabar (INSERT o UPDATE) ───────────────────────────────────────────────
    public async Task<GastoDto> GrabarGastoAsync(int empresaId, GrabarGastoDto dto, string usuario, CancellationToken ct = default)
    {
        const string sqlCheck = """
            SELECT MovimientoId FROM dbo.Movimiento
            WHERE EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(Documento))) = UPPER(@Documento)
              AND UPPER(LTRIM(RTRIM(Recibo)))    = UPPER(@Recibo)
              AND UPPER(LTRIM(RTRIM(Op)))        = 'E'
            """;

        const string sqlUpdate = """
            UPDATE dbo.Movimiento SET
                Fecha    = @Fecha,
                DNI      = @DNI,
                Afiliado = @Afiliado,
                Concepto = @Concepto,
                CCodigo  = @CCodigo,
                Grupo    = @Grupo,
                MontoS   = @MontoS,
                MontoD   = @MontoD,
                Moneda   = @Moneda,
                Mes      = @Mes,
                Anno     = @Anno,
                Obs      = @Obs,
                Usuario  = @Usuario,
                FechaModificacion = GETDATE()
            WHERE MovimientoId = @MovimientoId
            """;

        const string sqlInsert = """
            INSERT INTO dbo.Movimiento
                (EmpresaId, Documento, Recibo, Fecha, Op, DNI, Afiliado,
                 Concepto, CCodigo, Grupo, MontoS, MontoD, Moneda,
                 Mes, Anno, Obs, Usuario, Estado, FechaCreacion)
            VALUES
                (@EmpresaId, @Documento, @Recibo, @Fecha, 'E', @DNI, @Afiliado,
                 @Concepto, @CCodigo, @Grupo, @MontoS, @MontoD, @Moneda,
                 @Mes, @Anno, @Obs, @Usuario, 1, GETDATE());
            SELECT SCOPE_IDENTITY();
            """;

        using var conn = CreateConnection();
        await conn.OpenAsync(ct);

        // Verificar si ya existe
        int? existingId = null;
        using (var cmd = new SqlCommand(sqlCheck, conn))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@Documento",  dto.Documento.Trim());
            cmd.Parameters.AddWithValue("@Recibo",     dto.Recibo.Trim().ToUpperInvariant());
            var scalar = await cmd.ExecuteScalarAsync(ct);
            if (scalar != null && scalar != DBNull.Value)
                existingId = Convert.ToInt32(scalar);
        }

        int movimientoId;
        if (existingId.HasValue)
        {
            // UPDATE
            using var cmd = new SqlCommand(sqlUpdate, conn);
            cmd.Parameters.AddWithValue("@MovimientoId", existingId.Value);
            AddCommonParams(cmd, dto, usuario);
            await cmd.ExecuteNonQueryAsync(ct);
            movimientoId = existingId.Value;
        }
        else
        {
            // INSERT
            using var cmd = new SqlCommand(sqlInsert, conn);
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@Documento",  dto.Documento.Trim());
            cmd.Parameters.AddWithValue("@Recibo",     dto.Recibo.Trim().ToUpperInvariant());
            AddCommonParams(cmd, dto, usuario);
            var scalar = await cmd.ExecuteScalarAsync(ct);
            movimientoId = Convert.ToInt32(scalar);
        }

        return (await ObtenerGastoAsync(empresaId, dto.Documento, dto.Recibo, ct))!;
    }

    // ── Eliminar ──────────────────────────────────────────────────────────────
    public async Task<int> EliminarGastoAsync(int empresaId, string documento, string recibo, CancellationToken ct = default)
    {
        const string sql = """
            DELETE FROM dbo.Movimiento
            WHERE EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(Documento))) = UPPER(@Documento)
              AND UPPER(LTRIM(RTRIM(Recibo)))    = UPPER(@Recibo)
              AND UPPER(LTRIM(RTRIM(Op)))        = 'E'
            """;

        using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Documento",  documento);
        cmd.Parameters.AddWithValue("@Recibo",     recibo);
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────
    private static void AddCommonParams(SqlCommand cmd, GrabarGastoDto dto, string usuario)
    {
        cmd.Parameters.AddWithValue("@Fecha",    dto.Fecha);
        cmd.Parameters.AddWithValue("@DNI",      (object?)dto.DNI     ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Afiliado", (object?)dto.Afiliado ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Concepto", (object?)dto.Concepto ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@CCodigo",  (object?)dto.CCodigo  ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Grupo",    (object?)dto.Grupo    ?? DBNull.Value);
        // La pantalla grababa «Dólares» con tilde y el importe siempre en MontoS: el detalle
        // de gastos lo sumaba como soles y las consultas que buscan 'DOLARES' no lo veían.
        var moneda = Monedas.Normalizar(dto.Moneda);
        var monto  = dto.MontoS != 0 ? dto.MontoS : dto.MontoD;
        var enDolares = moneda == Monedas.Dolares;
        cmd.Parameters.AddWithValue("@MontoS",   enDolares ? 0m : monto);
        cmd.Parameters.AddWithValue("@MontoD",   enDolares ? monto : 0m);
        cmd.Parameters.AddWithValue("@Moneda",   moneda);
        cmd.Parameters.AddWithValue("@Mes",      (object?)dto.Mes      ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Anno",     (object?)dto.Anno     ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Obs",      (object?)dto.Obs      ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Usuario",  usuario);
    }

    private static GastoDto MapRow(SqlDataReader r) => new()
    {
        MovimientoId = r.GetInt32(r.GetOrdinal("MovimientoId")),
        Documento    = r.GetString(r.GetOrdinal("Documento")),
        Recibo       = r.GetString(r.GetOrdinal("Recibo")),
        Fecha        = r.IsDBNull(r.GetOrdinal("Fecha"))    ? null : r.GetDateTime(r.GetOrdinal("Fecha")),
        DNI          = r.IsDBNull(r.GetOrdinal("DNI"))      ? null : r.GetString(r.GetOrdinal("DNI")),
        Afiliado     = r.IsDBNull(r.GetOrdinal("Afiliado")) ? null : r.GetString(r.GetOrdinal("Afiliado")),
        Concepto     = r.IsDBNull(r.GetOrdinal("Concepto")) ? null : r.GetString(r.GetOrdinal("Concepto")),
        CCodigo      = r.IsDBNull(r.GetOrdinal("CCodigo"))  ? null : r.GetString(r.GetOrdinal("CCodigo")),
        Grupo        = r.IsDBNull(r.GetOrdinal("Grupo"))    ? null : r.GetString(r.GetOrdinal("Grupo")),
        MontoS       = r.IsDBNull(r.GetOrdinal("MontoS"))   ? 0    : r.GetDecimal(r.GetOrdinal("MontoS")),
        MontoD       = r.IsDBNull(r.GetOrdinal("MontoD"))   ? 0    : r.GetDecimal(r.GetOrdinal("MontoD")),
        Moneda       = r.IsDBNull(r.GetOrdinal("Moneda"))   ? null : r.GetString(r.GetOrdinal("Moneda")),
        Mes          = r.IsDBNull(r.GetOrdinal("Mes"))      ? null : r.GetString(r.GetOrdinal("Mes")),
        Anno         = r.IsDBNull(r.GetOrdinal("Anno"))     ? null : r.GetInt32(r.GetOrdinal("Anno")),
        Obs          = r.IsDBNull(r.GetOrdinal("Obs"))      ? null : r.GetString(r.GetOrdinal("Obs")),
    };
}
