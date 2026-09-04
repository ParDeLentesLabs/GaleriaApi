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
        // SituacionActual no tiene columna Grupo; filtramos por CancelaMantenimiento en Padron
        // para mostrar las deudas relacionadas con mantenimiento
        var where = """
            WHERE sa.EmpresaId = @EmpresaId
              AND (sa.SaldoSoles > 0 OR sa.SaldoDolares > 0)
              AND p.Puesto IS NOT NULL
            """;
        if (!string.IsNullOrWhiteSpace(piso)) where += " AND UPPER(ISNULL(p.PisoTexto,'')) = UPPER(@Piso)";

        var sql = $"""
            SELECT sa.Tienda,
                   ISNULL(p.Nombre,'')          AS Nombre,
                   ISNULL(p.PisoTexto,'')       AS Piso,
                   ISNULL(sa.SaldoSoles,0)      AS SaldoSoles,
                   ISNULL(sa.SaldoDolares,0)    AS SaldoDolares,
                   ISNULL(p.CancelaMantenimiento,'PENDIENTE') AS Concepto,
                   NULL                         AS FechaVencimiento
            FROM dbo.SituacionActual sa
            INNER JOIN dbo.PadronActivo p
                ON p.EmpresaId = sa.EmpresaId
               AND LTRIM(RTRIM(p.Puesto)) = LTRIM(RTRIM(sa.Tienda))
               AND ISNULL(p.Activo,'S') <> 'N'
            {where}
            ORDER BY p.PisoTexto, sa.Tienda;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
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
