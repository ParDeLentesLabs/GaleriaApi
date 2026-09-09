using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class ReportesRepository : BaseRepository, IReportesRepository
{
    public ReportesRepository(IConfiguration configuration) : base(configuration) { }

    public async Task<IReadOnlyList<MovimientoCajaDto>> ObtenerMovimientoCajaAsync(
        int empresaId, DateTime? fechaDesde, DateTime? fechaHasta, string? grupo, CancellationToken ct = default)
    {
        var where = "WHERE EmpresaId = @EmpresaId AND Op = 'I' AND ISNULL(Estado,0) = 1 AND Serie IS NOT NULL";
        if (fechaDesde.HasValue)  where += " AND Fecha >= @FechaDesde";
        if (fechaHasta.HasValue)  where += " AND Fecha <= @FechaHasta";
        if (!string.IsNullOrWhiteSpace(grupo)) where += " AND Grupo = @Grupo";

        var sql = $"""
            SELECT ISNULL(Recibo,'')    AS Recibo,
                   Fecha,
                   ISNULL(Op,'')        AS Op,
                   ISNULL(Codigo,'')    AS Tienda,
                   ISNULL(Concepto,'') AS Concepto,
                   ISNULL(Grupo,'')    AS Grupo,
                   ISNULL(MontoS,0)    AS MontoS,
                   ISNULL(MontoD,0)    AS MontoD,
                   ISNULL(Moneda,'')   AS Moneda,
                   Obs,
                   ISNULL(Afiliado,'') AS Afiliado,
                   ISNULL(Usuario,'')  AS Usuario
            FROM dbo.Movimiento
            {where}
            ORDER BY Fecha DESC, Recibo DESC;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        if (fechaDesde.HasValue)  cmd.Parameters.AddWithValue("@FechaDesde", fechaDesde.Value.Date);
        if (fechaHasta.HasValue)  cmd.Parameters.AddWithValue("@FechaHasta", fechaHasta.Value.Date);
        if (!string.IsNullOrWhiteSpace(grupo)) cmd.Parameters.AddWithValue("@Grupo", grupo);

        var list = new List<MovimientoCajaDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new MovimientoCajaDto
            {
                Recibo    = r.GetString(r.GetOrdinal("Recibo")),
                Fecha     = r.IsDBNull(r.GetOrdinal("Fecha")) ? DateTime.MinValue : r.GetDateTime(r.GetOrdinal("Fecha")),
                Op        = r.GetString(r.GetOrdinal("Op")),
                Tienda    = r.GetString(r.GetOrdinal("Tienda")),
                Concepto  = r.GetString(r.GetOrdinal("Concepto")),
                Grupo     = r.GetString(r.GetOrdinal("Grupo")),
                MontoS    = r.GetDecimal(r.GetOrdinal("MontoS")),
                MontoD    = r.GetDecimal(r.GetOrdinal("MontoD")),
                Moneda    = r.GetString(r.GetOrdinal("Moneda")),
                Obs       = r.IsDBNull(r.GetOrdinal("Obs")) ? null : r.GetString(r.GetOrdinal("Obs")),
                Afiliado  = r.GetString(r.GetOrdinal("Afiliado")),
                Usuario   = r.GetString(r.GetOrdinal("Usuario")),
            });
        return list;
    }

    public async Task<IReadOnlyList<ReciboAnuladoDto>> ObtenerRecibosAnuladosAsync(
        int empresaId, DateTime? fechaDesde, DateTime? fechaHasta, CancellationToken ct = default)
    {
        // Recibos anulados: AnularReciboAsync / AnularEgresoCajaAsync dejan Estado = 0 y FechaAnu.
        // Estado = 1 es un recibo VÁLIDO (no anulado). Se exige Serie para no confundir con las
        // cuotas generadas (Estado = 0, sin Serie). Neg guarda "Neg" (pago > saldo), no 'ANULADO'.
        var where = "WHERE EmpresaId = @EmpresaId AND Op IN ('I','EC') AND Serie IS NOT NULL AND (FechaAnu IS NOT NULL OR ISNULL(Estado,0) = 0)";
        if (fechaDesde.HasValue) where += " AND Fecha >= @FechaDesde";
        if (fechaHasta.HasValue) where += " AND Fecha <= @FechaHasta";

        var sql = $"""
            SELECT ISNULL(Recibo,'') AS Recibo, Fecha,
                   ISNULL(Codigo,'')    AS Tienda,
                   ISNULL(Concepto,'') AS Concepto,
                   ISNULL(Grupo,'')    AS Grupo,
                   ISNULL(MontoS,0)    AS MontoS,
                   ISNULL(MontoD,0)    AS MontoD,
                   ISNULL(Moneda,'')   AS Moneda,
                   ISNULL(Afiliado,'') AS Afiliado,
                   ISNULL(Usuario,'')  AS Usuario,
                   FechaAnu            AS FechaAnulacion
            FROM dbo.Movimiento
            {where}
            ORDER BY Fecha DESC;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        if (fechaDesde.HasValue) cmd.Parameters.AddWithValue("@FechaDesde", fechaDesde.Value.Date);
        if (fechaHasta.HasValue) cmd.Parameters.AddWithValue("@FechaHasta", fechaHasta.Value.Date);

        var list = new List<ReciboAnuladoDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new ReciboAnuladoDto
            {
                Recibo         = r.GetString(r.GetOrdinal("Recibo")),
                Fecha          = r.IsDBNull(r.GetOrdinal("Fecha")) ? DateTime.MinValue : r.GetDateTime(r.GetOrdinal("Fecha")),
                Tienda         = r.GetString(r.GetOrdinal("Tienda")),
                Concepto       = r.GetString(r.GetOrdinal("Concepto")),
                Grupo          = r.GetString(r.GetOrdinal("Grupo")),
                MontoS         = r.GetDecimal(r.GetOrdinal("MontoS")),
                MontoD         = r.GetDecimal(r.GetOrdinal("MontoD")),
                Moneda         = r.GetString(r.GetOrdinal("Moneda")),
                Afiliado       = r.GetString(r.GetOrdinal("Afiliado")),
                Usuario        = r.GetString(r.GetOrdinal("Usuario")),
                FechaAnulacion = r.IsDBNull(r.GetOrdinal("FechaAnulacion")) ? null : r.GetDateTime(r.GetOrdinal("FechaAnulacion")),
            });
        return list;
    }

    public async Task<IReadOnlyList<FechaVencimientoDto>> ObtenerFechasVencimientoAsync(
        int empresaId, int? diasAnticipacion, bool soloProximos, CancellationToken ct = default)
    {
        var dias = diasAnticipacion ?? 60;
        var hoy = DateTime.Today;

        var filtroFecha = soloProximos ? "\n              AND FechaFin <= @FechaLimite" : "";
        var sql = $"""
            SELECT LTRIM(RTRIM(ISNULL(Puesto,'')))  AS Tienda,
                   LTRIM(RTRIM(ISNULL(Nombre,'')))  AS Nombre,
                   ISNULL(PisoTexto,'')             AS Piso,
                   FechaFin                         AS FechaVen,
                   ISNULL(DNI,'')                   AS DNI,
                   ISNULL(Telefono,'')              AS Telefono,
                   ISNULL(Activo,'S')               AS Activo
            FROM dbo.PadronActivo
            WHERE EmpresaId = @EmpresaId
              AND FechaFin IS NOT NULL{filtroFecha}
            ORDER BY FechaFin ASC;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        if (soloProximos)
            cmd.Parameters.AddWithValue("@FechaLimite", hoy.AddDays(dias));

        var list = new List<FechaVencimientoDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            DateTime? fv = r.IsDBNull(r.GetOrdinal("FechaVen")) ? null : r.GetDateTime(r.GetOrdinal("FechaVen"));
            int diasRestantes = fv.HasValue ? (int)(fv.Value - hoy).TotalDays : 999;
            string activo = r.GetString(r.GetOrdinal("Activo"));
            string estado = diasRestantes < 0 ? "VENCIDO" : diasRestantes == 0 ? "HOY" : diasRestantes <= 30 ? "PRÓXIMO" : "VIGENTE";
            if (activo == "N") estado = "INACTIVO";

            list.Add(new FechaVencimientoDto
            {
                Tienda          = r.GetString(r.GetOrdinal("Tienda")),
                Nombre          = r.GetString(r.GetOrdinal("Nombre")),
                Piso            = r.GetString(r.GetOrdinal("Piso")),
                FechaVencimiento = fv,
                DiasRestantes   = diasRestantes,
                Estado          = estado,
                DNI             = r.IsDBNull(r.GetOrdinal("DNI")) ? null : r.GetString(r.GetOrdinal("DNI")),
                Telefono        = r.IsDBNull(r.GetOrdinal("Telefono")) ? null : r.GetString(r.GetOrdinal("Telefono")),
            });
        }
        return list;
    }

    public async Task<IReadOnlyList<DetalleGastoDto>> ObtenerDetalleGastosAsync(
        int empresaId, DateTime? fechaDesde, DateTime? fechaHasta, CancellationToken ct = default)
    {
        var where = "WHERE EmpresaId = @EmpresaId AND UPPER(ISNULL(Op,'')) = 'E'";
        if (fechaDesde.HasValue) where += " AND Fecha >= @FechaDesde";
        if (fechaHasta.HasValue) where += " AND Fecha <= @FechaHasta";

        var sql = $"""
            SELECT ISNULL(Recibo,'')    AS Recibo,
                   Fecha,
                   ISNULL(Documento,'') AS Documento,
                   ISNULL(Afiliado,'')  AS Afiliado,
                   ISNULL(DNI,'')       AS DNI,
                   ISNULL(Concepto,'')  AS Concepto,
                   ISNULL(MontoS,0)     AS MontoS,
                   ISNULL(MontoD,0)     AS MontoD,
                   ISNULL(Moneda,'')    AS Moneda,
                   Obs,
                   ISNULL(Usuario,'')   AS Usuario
            FROM dbo.Movimiento
            {where}
            ORDER BY Fecha DESC;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        if (fechaDesde.HasValue) cmd.Parameters.AddWithValue("@FechaDesde", fechaDesde.Value.Date);
        if (fechaHasta.HasValue) cmd.Parameters.AddWithValue("@FechaHasta", fechaHasta.Value.Date);

        var list = new List<DetalleGastoDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new DetalleGastoDto
            {
                Recibo   = r.GetString(r.GetOrdinal("Recibo")),
                Fecha    = r.GetDateTime(r.GetOrdinal("Fecha")),
                Documento = r.GetString(r.GetOrdinal("Documento")),
                Afiliado = r.GetString(r.GetOrdinal("Afiliado")),
                DNI      = r.GetString(r.GetOrdinal("DNI")),
                Concepto = r.GetString(r.GetOrdinal("Concepto")),
                MontoS   = r.GetDecimal(r.GetOrdinal("MontoS")),
                MontoD   = r.GetDecimal(r.GetOrdinal("MontoD")),
                Moneda   = r.GetString(r.GetOrdinal("Moneda")),
                Obs      = r.IsDBNull(r.GetOrdinal("Obs")) ? null : r.GetString(r.GetOrdinal("Obs")),
                Usuario  = r.GetString(r.GetOrdinal("Usuario")),
            });
        return list;
    }

    public async Task<IReadOnlyList<DeudaMantenimientoDto>> ObtenerDeudasMantenimientoAsync(
        int empresaId, string? piso, CancellationToken ct = default)
    {
        // Este reporte leia dbo.SituacionActual, que es el saldo acumulado heredado de
        // FoxPro y que el flujo de cuotas y pagos ya no mantiene al dia. Salian tres cosas
        // mal a la vez: saldos en negativo cuando el inquilino pagaba en dolares, el saldo
        // total del contrato en vez de la deuda de mantenimiento, y la tienda repetida una
        // vez por cada contrato suyo (el join iba por Puesto, sin el Reg).
        //
        // Ahora se calcula igual que Deudores: cuotas de mantenimiento pendientes mas los
        // cargos de CtaCte que no tienen cuota espejo, menos la parte de los recibos que no
        // se aplico a ninguna cuota. Asi el reporte y Cobranzas dicen el mismo numero.
        var filtroPiso = string.IsNullOrWhiteSpace(piso)
            ? string.Empty
            : " AND UPPER(ISNULL(p.PisoTexto,'')) = UPPER(@Piso)";

        var sql = $"""
            WITH Cuotas AS (
                SELECT x.Puesto, x.Reg,
                       SUM(CASE WHEN x.EsSoles = 1 THEN x.Saldo ELSE 0 END) AS CuotaSoles,
                       SUM(CASE WHEN x.EsSoles = 0 THEN x.Saldo ELSE 0 END) AS CuotaDolares
                FROM (
                    SELECT LTRIM(RTRIM(m.Codigo)) AS Puesto,
                           m.Reg,
                           CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(m.Moneda,'SOLES')))) IN ('SOLES','MN','S/','PEN')
                                THEN 1 ELSE 0 END AS EsSoles,
                           CASE WHEN UPPER(ISNULL(m.Moneda,'SOLES')) = 'SOLES'
                                THEN ISNULL(m.MontoS, ISNULL(m.MontoD, 0))
                                ELSE ISNULL(NULLIF(m.MontoD, 0), ISNULL(m.MontoS, 0)) END
                           - ISNULL(pg.Pagado, 0) AS Saldo
                    FROM dbo.Movimiento m
                    OUTER APPLY (
                        SELECT SUM(pc.Monto) AS Pagado
                        FROM dbo.PagoCuota pc
                        WHERE pc.EmpresaId = m.EmpresaId AND pc.CuotaId = m.MovimientoId AND pc.Anulado = 0
                    ) pg
                    WHERE m.EmpresaId = @EmpresaId
                      AND m.Op     = 'I'
                      AND m.Serie  IS NULL
                      AND m.Mes    IS NOT NULL
                      AND m.Recibo IS NULL
                      AND ISNULL(m.Estado, 0) = 0
                      AND UPPER(LTRIM(RTRIM(ISNULL(m.Grupo,'')))) = 'MANTENIMIENTO'
                ) x
                GROUP BY x.Puesto, x.Reg
            ),
            Cargos AS (
                -- Cargos historicos de CtaCte que no tienen cuota espejo en Movimiento.
                SELECT LTRIM(RTRIM(cc.Puesto)) AS Puesto,
                       cc.Reg,
                       SUM(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(cc.Moneda,'MN')))) IN ('SOLES','MN','S/','PEN')
                                THEN ISNULL(cc.MontoD, 0) ELSE 0 END) AS DeudaSoles,
                       SUM(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(cc.Moneda,'MN')))) IN ('DOLARES','ME','DOLAR','USD')
                                THEN ISNULL(cc.MontoD, 0) ELSE 0 END) AS DeudaDolares
                FROM dbo.CtaCte cc
                WHERE cc.EmpresaId = @EmpresaId
                  AND UPPER(LTRIM(RTRIM(ISNULL(cc.Grupo,'')))) = 'MANTENIMIENTO'
                  AND ISNULL(cc.FFinal, cc.FechaVen) < CAST(GETDATE() AS date)
                  AND NOT EXISTS (
                        SELECT 1 FROM dbo.Movimiento mc
                        WHERE mc.EmpresaId = cc.EmpresaId
                          AND LTRIM(RTRIM(mc.Codigo)) = LTRIM(RTRIM(cc.Puesto))
                          AND mc.Reg   = cc.Reg
                          AND mc.Op    = 'I'
                          AND mc.Serie IS NULL
                          AND mc.Mes   IS NOT NULL
                          AND UPPER(LTRIM(RTRIM(ISNULL(mc.Grupo,'')))) = 'MANTENIMIENTO'
                          AND mc.Anno  = cc.Anno
                          AND TRY_CAST(mc.Mes AS int) = TRY_CAST(cc.Mes AS int))
                GROUP BY LTRIM(RTRIM(cc.Puesto)), cc.Reg
            ),
            PagosLibres AS (
                -- Lo cobrado que no quedo aplicado a una cuota amortiza los cargos viejos.
                SELECT LTRIM(RTRIM(m.Codigo)) AS Puesto,
                       m.Reg,
                       SUM(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(m.Moneda,'SOLES')))) IN ('SOLES','MN','S/','PEN')
                                THEN ISNULL(m.MontoS, 0) - ISNULL(a.Asignado, 0) ELSE 0 END) AS PagoSoles,
                       SUM(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(m.Moneda,'SOLES')))) IN ('DOLARES','ME','DOLAR','USD')
                                THEN ISNULL(m.MontoD, 0) - ISNULL(a.Asignado, 0) ELSE 0 END) AS PagoDolares
                FROM dbo.Movimiento m
                OUTER APPLY (
                    SELECT SUM(pc.Monto) AS Asignado
                    FROM dbo.PagoCuota pc
                    WHERE pc.EmpresaId = m.EmpresaId AND pc.ReciboId = m.MovimientoId AND pc.Anulado = 0
                ) a
                WHERE m.EmpresaId = @EmpresaId
                  AND m.Op    = 'I'
                  AND m.Serie IS NOT NULL
                  AND ISNULL(m.Estado, 0) = 1
                  AND UPPER(LTRIM(RTRIM(ISNULL(m.Grupo,'')))) = 'MANTENIMIENTO'
                GROUP BY LTRIM(RTRIM(m.Codigo)), m.Reg
            )
            SELECT
                LTRIM(RTRIM(p.Puesto))                          AS Tienda,
                ISNULL(NULLIF(LTRIM(RTRIM(inq.Nombre)), ''),
                       ISNULL(p.Nombre, ''))                    AS Nombre,
                ISNULL(p.PisoTexto, '')                         AS Piso,
                CASE WHEN ISNULL(c.DeudaSoles,0) - ISNULL(pl.PagoSoles,0) + ISNULL(q.CuotaSoles,0) > 0
                     THEN ISNULL(c.DeudaSoles,0) - ISNULL(pl.PagoSoles,0) + ISNULL(q.CuotaSoles,0)
                     ELSE 0 END                                 AS SaldoSoles,
                CASE WHEN ISNULL(c.DeudaDolares,0) - ISNULL(pl.PagoDolares,0) + ISNULL(q.CuotaDolares,0) > 0
                     THEN ISNULL(c.DeudaDolares,0) - ISNULL(pl.PagoDolares,0) + ISNULL(q.CuotaDolares,0)
                     ELSE 0 END                                 AS SaldoDolares,
                ISNULL(p.CancelaMantenimiento,'PENDIENTE')      AS Concepto,
                NULL                                            AS FechaVencimiento
            FROM dbo.PadronActivo p
            LEFT JOIN dbo.Inquilino inq ON inq.InquilinoId = p.InquilinoId
            LEFT JOIN Cargos      c  ON c.Puesto  = LTRIM(RTRIM(p.Puesto)) AND c.Reg  = p.Reg
            LEFT JOIN Cuotas      q  ON q.Puesto  = LTRIM(RTRIM(p.Puesto)) AND q.Reg  = p.Reg
            LEFT JOIN PagosLibres pl ON pl.Puesto = LTRIM(RTRIM(p.Puesto)) AND pl.Reg = p.Reg
            WHERE p.EmpresaId = @EmpresaId
              AND ISNULL(p.Activo,'S') <> 'N'
              AND p.Puesto IS NOT NULL{filtroPiso}
            ORDER BY p.PisoTexto, p.Puesto;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 120 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        if (!string.IsNullOrWhiteSpace(piso)) cmd.Parameters.AddWithValue("@Piso", piso);

        var list = new List<DeudaMantenimientoDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new DeudaMantenimientoDto
            {
                Tienda          = r.GetString(r.GetOrdinal("Tienda")),
                Nombre          = r.GetString(r.GetOrdinal("Nombre")),
                Piso            = r.GetString(r.GetOrdinal("Piso")),
                SaldoSoles      = r.GetDecimal(r.GetOrdinal("SaldoSoles")),
                SaldoDolares    = r.GetDecimal(r.GetOrdinal("SaldoDolares")),
                Concepto        = r.GetString(r.GetOrdinal("Concepto")),
                FechaVencimiento = null,
            });
        return list;
    }

    public async Task<IReadOnlyList<MovimientoCajaDto>> ObtenerEgresoCajaAsync(
        int empresaId, DateTime? fechaDesde, DateTime? fechaHasta, string? concepto, CancellationToken ct = default)
    {
        var where = "WHERE EmpresaId = @EmpresaId AND Op = 'EC' AND ISNULL(Estado,1) <> 0";
        if (fechaDesde.HasValue)                    where += " AND Fecha >= @FechaDesde";
        if (fechaHasta.HasValue)                    where += " AND Fecha <= @FechaHasta";
        if (!string.IsNullOrWhiteSpace(concepto))   where += " AND Concepto = @Concepto";

        var sql = $"""
            SELECT ISNULL(Recibo,'')    AS Recibo,
                   Fecha,
                   ISNULL(Op,'')        AS Op,
                   ISNULL(Codigo,'')    AS Tienda,
                   ISNULL(Concepto,'') AS Concepto,
                   ISNULL(Grupo,'')    AS Grupo,
                   ISNULL(MontoS,0)    AS MontoS,
                   ISNULL(MontoD,0)    AS MontoD,
                   ISNULL(Moneda,'')   AS Moneda,
                   Obs,
                   ISNULL(Afiliado,'') AS Afiliado,
                   ISNULL(Usuario,'')  AS Usuario
            FROM dbo.Movimiento
            {where}
            ORDER BY Fecha DESC, Recibo DESC;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        if (fechaDesde.HasValue)                    cmd.Parameters.AddWithValue("@FechaDesde", fechaDesde.Value.Date);
        if (fechaHasta.HasValue)                    cmd.Parameters.AddWithValue("@FechaHasta", fechaHasta.Value.Date);
        if (!string.IsNullOrWhiteSpace(concepto))   cmd.Parameters.AddWithValue("@Concepto", concepto);

        var list = new List<MovimientoCajaDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new MovimientoCajaDto
            {
                Recibo   = r.GetString(r.GetOrdinal("Recibo")),
                Fecha    = r.IsDBNull(r.GetOrdinal("Fecha")) ? DateTime.MinValue : r.GetDateTime(r.GetOrdinal("Fecha")),
                Op       = r.GetString(r.GetOrdinal("Op")),
                Tienda   = r.GetString(r.GetOrdinal("Tienda")),
                Concepto = r.GetString(r.GetOrdinal("Concepto")),
                Grupo    = r.GetString(r.GetOrdinal("Grupo")),
                MontoS   = r.GetDecimal(r.GetOrdinal("MontoS")),
                MontoD   = r.GetDecimal(r.GetOrdinal("MontoD")),
                Moneda   = r.GetString(r.GetOrdinal("Moneda")),
                Obs      = r.IsDBNull(r.GetOrdinal("Obs")) ? null : r.GetString(r.GetOrdinal("Obs")),
                Afiliado = r.GetString(r.GetOrdinal("Afiliado")),
                Usuario  = r.GetString(r.GetOrdinal("Usuario")),
            });
        return list;
    }

    public async Task<IReadOnlyList<AcumuladoMesDto>> ObtenerAcumuladoIngresosAsync(
        int empresaId, int anio, CancellationToken ct = default)
    {
        const string sql = """
            SELECT
                YEAR(Fecha)              AS Anio,
                MONTH(Fecha)             AS Mes,
                ISNULL(Grupo,'')         AS Grupo,
                SUM(ISNULL(MontoS,0))    AS TotalSoles,
                SUM(ISNULL(MontoD,0))    AS TotalDolares,
                COUNT(*)                 AS Cantidad
            FROM dbo.Movimiento
            WHERE EmpresaId = @EmpresaId
              AND Op = 'I'
              -- Solo recibos válidos: Estado = 1 y con Serie. Antes se usaba Estado <> 1, que
              -- excluía los cobros reales y sumaba las cuotas pendientes (cargos) como ingreso.
              AND ISNULL(Estado,0) = 1
              AND Serie IS NOT NULL
              AND YEAR(Fecha) = @Anio
            GROUP BY YEAR(Fecha), MONTH(Fecha), ISNULL(Grupo,'')
            ORDER BY Mes, ISNULL(Grupo,'');
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Anio", anio);

        var list = new List<AcumuladoMesDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new AcumuladoMesDto
            {
                Anio         = r.GetInt32(r.GetOrdinal("Anio")),
                Mes          = r.GetInt32(r.GetOrdinal("Mes")),
                Grupo        = r.GetString(r.GetOrdinal("Grupo")),
                TotalSoles   = r.GetDecimal(r.GetOrdinal("TotalSoles")),
                TotalDolares = r.GetDecimal(r.GetOrdinal("TotalDolares")),
                Cantidad     = r.GetInt32(r.GetOrdinal("Cantidad")),
            });
        return list;
    }

    public async Task<IReadOnlyList<AcumuladoMesDto>> ObtenerAcumuladoEgresosAsync(
        int empresaId, int anio, CancellationToken ct = default)
    {
        const string sql = """
            SELECT
                YEAR(Fecha)              AS Anio,
                MONTH(Fecha)             AS Mes,
                ISNULL(Grupo,'')         AS Grupo,
                SUM(ISNULL(MontoS,0))    AS TotalSoles,
                SUM(ISNULL(MontoD,0))    AS TotalDolares,
                COUNT(*)                 AS Cantidad
            FROM dbo.Movimiento
            WHERE EmpresaId = @EmpresaId
              AND Op IN ('EC','E')
              AND YEAR(Fecha) = @Anio
            GROUP BY YEAR(Fecha), MONTH(Fecha), ISNULL(Grupo,'')
            ORDER BY Mes, ISNULL(Grupo,'');
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Anio", anio);

        var list = new List<AcumuladoMesDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new AcumuladoMesDto
            {
                Anio         = r.GetInt32(r.GetOrdinal("Anio")),
                Mes          = r.GetInt32(r.GetOrdinal("Mes")),
                Grupo        = r.GetString(r.GetOrdinal("Grupo")),
                TotalSoles   = r.GetDecimal(r.GetOrdinal("TotalSoles")),
                TotalDolares = r.GetDecimal(r.GetOrdinal("TotalDolares")),
                Cantidad     = r.GetInt32(r.GetOrdinal("Cantidad")),
            });
        return list;
    }
}
