using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Services;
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
        // Recibos válidos con la regla de anulados de la Caja; los importes de ingreso, con la regla única (SqlMontos).
        var where = $"WHERE m.EmpresaId = @EmpresaId AND m.Op = 'I' AND m.Serie IS NOT NULL AND {SqlMontos.ReciboAnulado("m")} = 0";
        if (fechaDesde.HasValue)  where += " AND m.Fecha >= @FechaDesde";
        if (fechaHasta.HasValue)  where += " AND m.Fecha <= @FechaHasta";
        if (!string.IsNullOrWhiteSpace(grupo)) where += " AND m.Grupo = @Grupo";

        var sql = $"""
            SELECT ISNULL(m.Recibo,'')    AS Recibo,
                   m.Fecha,
                   ISNULL(m.Op,'')        AS Op,
                   ISNULL(m.Codigo,'')    AS Tienda,
                   ISNULL(m.Concepto,'') AS Concepto,
                   ISNULL(m.Grupo,'')    AS Grupo,
                   ISNULL(m.MontoS,0)    AS MontoS,
                   ISNULL(m.MontoD,0)    AS MontoD,
                   ISNULL(m.Moneda,'')   AS Moneda,
                   m.Obs,
                   ISNULL(m.Afiliado,'') AS Afiliado,
                   ISNULL(m.Usuario,'')  AS Usuario,
                   {SqlMontos.IngresoSoles("m")}           AS IngresoSoles,
                   {SqlMontos.IngresoDolares("m")}         AS IngresoDolares,
                   {SqlMontos.DolaresCobradosEnSoles("m")} AS DolaresEnSoles
            FROM dbo.Movimiento m
            {where}
            ORDER BY m.Fecha DESC, m.Recibo DESC;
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
                IngresoSoles   = r.GetDecimal(r.GetOrdinal("IngresoSoles")),
                IngresoDolares = r.GetDecimal(r.GetOrdinal("IngresoDolares")),
                DolaresEnSoles = r.GetDecimal(r.GetOrdinal("DolaresEnSoles")),
            });
        return list;
    }

    /// <summary>
    /// Moneda en dólares, escrita como la haya dejado cada pantalla o FoxPro: la misma expresión que las reglas de
    /// ingresos de <see cref="SqlMontos"/> (<c>{0}</c> = alias de la tabla).
    /// </summary>
    private static readonly string SqlEsDolares = SqlMontos.EsDolares("{0}.Moneda");

    /// <summary>
    /// Importe de un egreso o gasto en su moneda. Los de dólares grabados antes del arreglo
    /// (y los que vengan de FoxPro) tienen el importe en MontoS: se toma la columna con dato.
    /// </summary>
    private const string SqlEgresoSoles = """
        CASE WHEN {1} = 0 THEN COALESCE(NULLIF({0}.MontoS, 0), {0}.MontoD, 0) ELSE 0 END
        """;

    private const string SqlEgresoDolares = """
        CASE WHEN {1} = 1 THEN COALESCE(NULLIF({0}.MontoD, 0), {0}.MontoS, 0) ELSE 0 END
        """;

    public async Task<CajaReporteDto> ObtenerCajaAsync(
        int empresaId, DateTime? fechaDesde, DateTime? fechaHasta, string? grupo, string? concepto,
        bool incluirAnulados, bool saldoAnteriorEnCero, CancellationToken ct = default)
    {
        // Como FoxPro (saldos.scx): todo lo de la caja elegida, recibo por recibo. Los recibos
        // (Op I con Serie) son ingresos; los egresos de caja (EC) y los gastos (E), salidas.
        // Un recibo en dólares que el inquilino pagó en soles (Soles > 0) entra a la caja en
        // soles: en 2025 fue más de la mitad de los recibos en dólares y, contado como dólares,
        // el arqueo por moneda no cuadraba. Los ingresos salen de la regla única de SqlMontos,
        // la misma del Acumulado de ingresos y del historial de recibos.
        var filtroGrupo    = grupo is null ? "" : "\n          AND UPPER(LTRIM(RTRIM(ISNULL(m.Grupo,'')))) = @Grupo";
        var filtroConcepto = concepto is null ? "" : "\n          AND UPPER(LTRIM(RTRIM(ISNULL(m.Concepto,'')))) = UPPER(@Concepto)";

        var cte = $"""
            WITH Base AS (
                SELECT m.MovimientoId,
                       UPPER(LTRIM(RTRIM(m.Op)))                   AS Op,
                       ISNULL(m.Recibo,'')                         AS Recibo,
                       m.Fecha,
                       ISNULL(m.Afiliado,'')                       AS Nombre,
                       m.Obs,
                       ISNULL(m.Concepto,'')                       AS Concepto,
                       UPPER(LTRIM(RTRIM(ISNULL(m.Grupo,''))))     AS Grupo,
                       ISNULL(m.Codigo,'')                         AS Tienda,
                       ISNULL(m.Usuario,'')                        AS Usuario,
                       {SqlMontos.ReciboAnulado("m")}              AS Anulado,
                       {string.Format(SqlEsDolares, "m")}          AS EsDol,
                       ISNULL(m.MontoS, 0)                         AS MontoS,
                       ISNULL(m.MontoD, 0)                         AS MontoD,
                       COALESCE(NULLIF(m.T_C, 0), NULLIF(m.TC, 0)) AS TipoCambio,
                       {SqlMontos.IngresoSoles("m")}               AS ReciboSoles,
                       {SqlMontos.IngresoDolares("m")}             AS ReciboDolares,
                       {SqlMontos.DolaresCobradosEnSoles("m")}     AS ReciboDolaresEnSoles
                FROM dbo.Movimiento m
                WHERE m.EmpresaId = @EmpresaId
                  AND ((UPPER(LTRIM(RTRIM(m.Op))) = 'I' AND m.Serie IS NOT NULL)
                       OR UPPER(LTRIM(RTRIM(m.Op))) IN ('EC', 'E')){filtroGrupo}{filtroConcepto}
            ),
            Montos AS (
                SELECT b.*,
                       CASE WHEN b.Op = 'I' THEN b.ReciboDolaresEnSoles ELSE 0 END AS DolaresEnSoles,
                       CASE WHEN b.Op = 'I' THEN b.ReciboSoles ELSE 0 END          AS IngresoSoles,
                       CASE WHEN b.Op = 'I' THEN b.ReciboDolares ELSE 0 END        AS IngresoDolares,
                       (1 - b.Anulado) * CASE WHEN b.Op <> 'I' AND b.EsDol = 0
                                              THEN COALESCE(NULLIF(b.MontoS, 0), b.MontoD)
                                              ELSE 0 END AS SalidaSoles,
                       (1 - b.Anulado) * CASE WHEN b.Op <> 'I' AND b.EsDol = 1
                                              THEN COALESCE(NULLIF(b.MontoD, 0), b.MontoS)
                                              ELSE 0 END AS SalidaDolares
                FROM Base b
            )
            """;

        var filtroDesde = fechaDesde.HasValue ? " AND Fecha >= @FechaDesde" : "";
        var filtroHasta = fechaHasta.HasValue ? " AND Fecha <= @FechaHasta" : "";
        var filtroAnulados = incluirAnulados ? "" : " AND Anulado = 0";
        var calcularAnterior = fechaDesde.HasValue && !saldoAnteriorEnCero;

        var sql = $"""
            {cte}
            SELECT ISNULL(SUM(IngresoSoles - SalidaSoles), 0)     AS SaldoSoles,
                   ISNULL(SUM(IngresoDolares - SalidaDolares), 0) AS SaldoDolares
            FROM Montos
            WHERE {(calcularAnterior ? "Fecha < @FechaDesde" : "1 = 0")};

            {cte}
            SELECT MovimientoId, Op, Recibo, Fecha, Nombre, Obs, Concepto, Grupo, Tienda, Usuario,
                   Anulado, EsDol, TipoCambio, DolaresEnSoles,
                   IngresoSoles, SalidaSoles, IngresoDolares, SalidaDolares
            FROM Montos
            WHERE 1 = 1{filtroDesde}{filtroHasta}{filtroAnulados}
            ORDER BY Fecha, CASE WHEN Op = 'I' THEN 0 ELSE 1 END, Recibo, MovimientoId;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 120 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        if (fechaDesde.HasValue) cmd.Parameters.Add("@FechaDesde", System.Data.SqlDbType.Date).Value = fechaDesde.Value.Date;
        if (fechaHasta.HasValue) cmd.Parameters.Add("@FechaHasta", System.Data.SqlDbType.Date).Value = fechaHasta.Value.Date;
        if (grupo is not null) cmd.Parameters.AddWithValue("@Grupo", grupo);
        if (concepto is not null) cmd.Parameters.AddWithValue("@Concepto", concepto);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        decimal anteriorSoles = 0, anteriorDolares = 0;
        if (await r.ReadAsync(ct))
        {
            anteriorSoles   = r.GetDecimal(0);
            anteriorDolares = r.GetDecimal(1);
        }

        var movimientos = new List<CajaMovimientoDto>();
        if (await r.NextResultAsync(ct))
        {
            while (await r.ReadAsync(ct))
            {
                var op = r.GetString(1);
                movimientos.Add(new CajaMovimientoDto
                {
                    MovimientoId   = r.GetInt32(0),
                    Op             = op,
                    Tipo           = op == "I" ? "INGRESO" : "SALIDA",
                    Recibo         = r.GetString(2),
                    Fecha          = r.IsDBNull(3) ? DateTime.MinValue : r.GetDateTime(3),
                    Nombre         = r.GetString(4),
                    Descripcion    = r.IsDBNull(5) ? null : r.GetString(5),
                    Concepto       = r.GetString(6),
                    Grupo          = r.GetString(7),
                    Tienda         = r.GetString(8),
                    Usuario        = r.GetString(9),
                    Anulado        = r.GetInt32(10) == 1,
                    Moneda         = r.GetInt32(11) == 1 ? "DOLARES" : "SOLES",
                    TipoCambio     = r.IsDBNull(12) ? null : r.GetDecimal(12),
                    DolaresEnSoles = r.GetDecimal(13),
                    IngresoSoles   = r.GetDecimal(14),
                    SalidaSoles    = r.GetDecimal(15),
                    IngresoDolares = r.GetDecimal(16),
                    SalidaDolares  = r.GetDecimal(17),
                });
            }
        }

        return new CajaReporteDto
        {
            SaldoAnteriorSoles   = anteriorSoles,
            SaldoAnteriorDolares = anteriorDolares,
            Movimientos          = movimientos,
        };
    }

    public async Task<CruceDatosDto> ObtenerCruceCobrosAnulacionesAsync(
        int empresaId, DateTime desde, DateTime hasta, string? grupo, string? usuario, string? tienda, CancellationToken ct = default)
    {
        // Los filtros opcionales se aplican igual a lo cobrado y a las anulaciones hechas en el período.
        var filtros = string.Empty;
        if (!string.IsNullOrWhiteSpace(grupo)) filtros += " AND UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))) = @Grupo";
        if (!string.IsNullOrWhiteSpace(usuario)) filtros += " AND LTRIM(RTRIM(ISNULL(m.Usuario, ''))) = @Usuario";
        if (!string.IsNullOrWhiteSpace(tienda)) filtros += " AND LTRIM(RTRIM(ISNULL(m.Codigo, ''))) = @Tienda";

        void Parametros(SqlCommand c)
        {
            c.Parameters.AddWithValue("@EmpresaId", empresaId);
            c.Parameters.AddWithValue("@Desde", desde.Date);
            c.Parameters.AddWithValue("@Hasta", hasta.Date);
            if (!string.IsNullOrWhiteSpace(grupo)) c.Parameters.AddWithValue("@Grupo", grupo.Trim().ToUpperInvariant());
            if (!string.IsNullOrWhiteSpace(usuario)) c.Parameters.AddWithValue("@Usuario", usuario.Trim());
            if (!string.IsNullOrWhiteSpace(tienda)) c.Parameters.AddWithValue("@Tienda", tienda.Trim());
        }

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await EsquemaFase2.AsegurarAsync(conn, ct);

        // 1. Los cobros del período (por fecha del recibo), con quién, cuándo y por qué se anuló cada anulado.
        var sqlRecibos = $"""
            SELECT m.MovimientoId,
                   LTRIM(RTRIM(ISNULL(m.Recibo, ''))),
                   m.Fecha,
                   LTRIM(RTRIM(ISNULL(m.Codigo, ''))),
                   m.Reg,
                   UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))),
                   NULLIF(LTRIM(RTRIM(m.Afiliado)), ''),
                   LTRIM(RTRIM(ISNULL(m.Usuario, ''))),
                   {string.Format(SqlEsDolares, "m")},
                   CAST({SqlMontos.ReciboEnSuMoneda("m")} AS decimal(18,2)),
                   CAST({SqlMontos.IngresoSolesDelRecibo("m")} AS decimal(18,2)),
                   CAST({SqlMontos.IngresoDolaresDelRecibo("m")} AS decimal(18,2)),
                   {SqlMontos.ReciboAnulado("m")},
                   m.FechaAnu,
                   a.AnuladoEl,
                   a.AnuladoPor,
                   a.Motivo
            FROM dbo.Movimiento m
            OUTER APPLY (
                SELECT TOP 1 x.FechaRegistro AS AnuladoEl, x.Usuario AS AnuladoPor, x.Motivo AS Motivo
                FROM dbo.ReciboAnulacion x
                WHERE x.EmpresaId = m.EmpresaId AND x.MovimientoId = m.MovimientoId
                ORDER BY x.ReciboAnulacionId DESC
            ) a
            WHERE m.EmpresaId = @EmpresaId
              AND m.Op = 'I'
              AND m.Serie IS NOT NULL
              AND m.Fecha >= @Desde AND m.Fecha <= @Hasta
              {filtros}
            ORDER BY m.Fecha, m.MovimientoId;
            """;

        var filas = new List<(int Id, string Recibo, DateTime Fecha, string Tienda, int? Reg, string Grupo, string? Afiliado, string Cajero,
            bool Dolares, decimal Monto, decimal Soles, decimal Dolar, bool Anulado, DateTime? FechaAnu, DateTime? AnuladoEl, string? AnuladoPor, string? Motivo)>();
        await using (var cmd = new SqlCommand(sqlRecibos, conn) { CommandTimeout = 60 })
        {
            Parametros(cmd);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                filas.Add((
                    r.GetInt32(0), r.GetString(1), r.GetDateTime(2), r.GetString(3),
                    r.IsDBNull(4) ? null : r.GetInt32(4), r.GetString(5), r.IsDBNull(6) ? null : r.GetString(6), r.GetString(7),
                    r.GetInt32(8) == 1, r.GetDecimal(9), r.GetDecimal(10), r.GetDecimal(11), r.GetInt32(12) == 1,
                    r.IsDBNull(13) ? null : r.GetDateTime(13), r.IsDBNull(14) ? null : r.GetDateTime(14),
                    r.IsDBNull(15) ? null : r.GetString(15), r.IsDBNull(16) ? null : r.GetString(16)));
            }
        }

        // 2. Las anulaciones HECHAS en el período, de cobros de cualquier fecha: cuántas por día y cuántas eran de cobros anteriores.
        var sqlAnulaciones = $"""
            SELECT m.FechaAnu, COUNT(*), SUM(CASE WHEN m.Fecha < @Desde THEN 1 ELSE 0 END)
            FROM dbo.Movimiento m
            WHERE m.EmpresaId = @EmpresaId
              AND m.Op = 'I'
              AND m.Serie IS NOT NULL
              AND m.FechaAnu >= @Desde AND m.FechaAnu <= @Hasta
              {filtros}
            GROUP BY m.FechaAnu;
            """;
        var porDia = new List<(DateTime Dia, int Cantidad, int DeCobrosAnteriores)>();
        await using (var cmd = new SqlCommand(sqlAnulaciones, conn) { CommandTimeout = 60 })
        {
            Parametros(cmd);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                porDia.Add((r.GetDateTime(0), r.GetInt32(1), r.GetInt32(2)));
        }

        // 3 y 4. De los anulados: qué cuotas pagaban (y si hoy están cobradas) y qué recibos vigentes las cobraron después.
        var cuotasPorRecibo = new Dictionary<int, List<CuotaDeReciboReporte>>();
        var nuevosPorRecibo = new Dictionary<int, SortedSet<string>>();
        var idsAnulados = filas.Where(f => f.Anulado).Select(f => f.Id).ToList();
        var hayPagoCuota = false;
        await using (var existe = new SqlCommand("SELECT CASE WHEN OBJECT_ID('dbo.PagoCuota', 'U') IS NULL THEN 0 ELSE 1 END;", conn))
            hayPagoCuota = Convert.ToInt32(await existe.ExecuteScalarAsync(ct)) == 1;

        if (hayPagoCuota)
        {
            foreach (var trozo in idsAnulados.Chunk(800))
            {
                var lista = string.Join(",", trozo);

                foreach (var (id, cuotas) in await LeerCuotasDeRecibosAsync(conn, empresaId, trozo, ct))
                    cuotasPorRecibo[id] = cuotas;

                // «Después»: un recibo vigente creado después de la anulación. FechaCreacion es UTC y el registro de la anulación, de Lima;
                // un anulado de antes del registro (sin hora) se compara solo por orden de creación.
                await using (var cmd = new SqlCommand($"""
                    SELECT DISTINCT pa.ReciboId, LTRIM(RTRIM(r2.Recibo))
                    FROM dbo.PagoCuota pa
                    JOIN dbo.Movimiento ra ON ra.MovimientoId = pa.ReciboId AND ra.EmpresaId = pa.EmpresaId
                    JOIN dbo.PagoCuota pn ON pn.EmpresaId = pa.EmpresaId AND pn.CuotaId = pa.CuotaId AND pn.Anulado = 0 AND pn.ReciboId <> pa.ReciboId
                    JOIN dbo.Movimiento r2 ON r2.MovimientoId = pn.ReciboId AND r2.EmpresaId = pn.EmpresaId
                    OUTER APPLY (
                        SELECT TOP 1 x.FechaRegistro FROM dbo.ReciboAnulacion x
                        WHERE x.EmpresaId = ra.EmpresaId AND x.MovimientoId = ra.MovimientoId ORDER BY x.ReciboAnulacionId DESC
                    ) an
                    WHERE pa.EmpresaId = @EmpresaId
                      AND pa.ReciboId IN ({lista})
                      AND ISNULL(r2.Estado, 0) = 1 AND r2.FechaAnu IS NULL
                      AND r2.MovimientoId > ra.MovimientoId
                      AND (an.FechaRegistro IS NULL OR DATEADD(HOUR, -5, r2.FechaCreacion) >= an.FechaRegistro);
                    """, conn) { CommandTimeout = 60 })
                {
                    cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                    await using var r = await cmd.ExecuteReaderAsync(ct);
                    while (await r.ReadAsync(ct))
                    {
                        var id = r.GetInt32(0);
                        if (!nuevosPorRecibo.TryGetValue(id, out var l)) nuevosPorRecibo[id] = l = new SortedSet<string>(StringComparer.Ordinal);
                        l.Add(r.GetString(1));
                    }
                }
            }
        }

        var recibos = filas.Select(f =>
        {
            cuotasPorRecibo.TryGetValue(f.Id, out var cuotas);
            nuevosPorRecibo.TryGetValue(f.Id, out var nuevos);
            return new ReciboCruceDto
            {
                MovimientoId = f.Id,
                Recibo = f.Recibo,
                Fecha = f.Fecha,
                Tienda = f.Tienda,
                Reg = f.Reg,
                Grupo = f.Grupo,
                Afiliado = f.Afiliado,
                Cajero = f.Cajero,
                Moneda = f.Dolares ? Monedas.Dolares : Monedas.Soles,
                Monto = f.Monto,
                IngresoSoles = f.Soles,
                IngresoDolares = f.Dolar,
                Anulado = f.Anulado,
                FechaAnulacion = f.FechaAnu,
                AnuladoEl = f.AnuladoEl,
                AnuladoPor = f.AnuladoPor,
                Motivo = f.Motivo,
                Periodo = EtiquetaMeses(cuotas),
                Cuotas = cuotas?.Select(c => c.CuotaId).Distinct().Count() ?? 0,
                CuotasCobradasDeNuevo = cuotas?.Where(c => c.Cerrada).Select(c => c.CuotaId).Distinct().Count() ?? 0,
                CobradoDeNuevoCon = nuevos is { Count: > 0 } ? string.Join(", ", nuevos) : null,
            };
        }).ToList();

        return new CruceDatosDto { Recibos = recibos, AnulacionesPorDia = porDia };
    }

    /// <summary>Una cuota a la que un recibo aplicó pagos, con su mes y si hoy está cobrada del todo.</summary>
    private readonly record struct CuotaDeReciboReporte(int CuotaId, int Mes, int Anno, bool Cerrada);

    /// <summary>
    /// Las cuotas a las que cada recibo aplicó pagos (también los ya anulados: la historia del recibo). Los recibos sin pagos por cuota
    /// (adelantos, contratos sin cuotas) no salen.
    /// </summary>
    private static async Task<Dictionary<int, List<CuotaDeReciboReporte>>> LeerCuotasDeRecibosAsync(
        SqlConnection conn, int empresaId, IEnumerable<int> reciboIds, CancellationToken ct)
    {
        var resultado = new Dictionary<int, List<CuotaDeReciboReporte>>();
        var lista = string.Join(",", reciboIds);
        if (lista.Length == 0) return resultado;

        await using var existe = new SqlCommand("SELECT CASE WHEN OBJECT_ID('dbo.PagoCuota', 'U') IS NULL THEN 0 ELSE 1 END;", conn);
        if (Convert.ToInt32(await existe.ExecuteScalarAsync(ct)) != 1) return resultado;

        await using var cmd = new SqlCommand($"""
            SELECT DISTINCT pc.ReciboId, c.MovimientoId, TRY_CAST(c.Mes AS int), c.Anno, CAST(ISNULL(c.Estado, 0) AS bit)
            FROM dbo.PagoCuota pc
            JOIN dbo.Movimiento c ON c.MovimientoId = pc.CuotaId AND c.EmpresaId = pc.EmpresaId
            WHERE pc.EmpresaId = @EmpresaId AND pc.ReciboId IN ({lista});
            """, conn) { CommandTimeout = 60 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var id = r.GetInt32(0);
            if (!resultado.TryGetValue(id, out var l)) resultado[id] = l = [];
            l.Add(new CuotaDeReciboReporte(r.GetInt32(1), r.IsDBNull(2) ? 0 : r.GetInt32(2), r.IsDBNull(3) ? 0 : r.GetInt32(3), r.GetBoolean(4)));
        }

        return resultado;
    }

    /// <summary>Los meses de las cuotas como «OCTUBRE 2026, NOVIEMBRE 2026», en orden; nulo si no hay.</summary>
    private static string? EtiquetaMeses(IEnumerable<CuotaDeReciboReporte>? cuotas)
    {
        var meses = cuotas?
            .Where(c => c.Mes is >= 1 and <= 12 && c.Anno > 0)
            .Select(c => (c.Anno, c.Mes)).Distinct().OrderBy(c => c.Anno).ThenBy(c => c.Mes)
            .Select(c => ReglasAnulacionRecibo.EtiquetaMesCompleto(c.Mes, c.Anno))
            .ToList();
        return meses is { Count: > 0 } ? string.Join(", ", meses) : null;
    }

    public async Task<IReadOnlyList<ReciboAnuladoDto>> ObtenerRecibosAnuladosAsync(
        int empresaId, DateTime? fechaDesde, DateTime? fechaHasta, CancellationToken ct = default)
    {
        // Recibos anulados: AnularReciboAsync / AnularEgresoCajaAsync dejan Estado = 0 y FechaAnu.
        // Estado = 1 es un recibo VÁLIDO (no anulado). Se exige Serie para no confundir con las
        // cuotas generadas (Estado = 0, sin Serie). Neg guarda "Neg" (pago > saldo), no 'ANULADO'.
        // Se filtra y ordena por la fecha de ANULACIÓN, como FoxPro (anulados.scx) y como dice
        // la ayuda: un recibo del 30/08 anulado el 02/09 es de la anulación de septiembre.
        // Los anulados viejos sin FechaAnu caen por la fecha del recibo.
        var where = "WHERE EmpresaId = @EmpresaId AND Op IN ('I','EC') AND Serie IS NOT NULL AND (FechaAnu IS NOT NULL OR ISNULL(Estado,0) = 0)";
        if (fechaDesde.HasValue) where += " AND COALESCE(FechaAnu, Fecha) >= @FechaDesde";
        if (fechaHasta.HasValue) where += " AND COALESCE(FechaAnu, Fecha) <= @FechaHasta";

        var sql = $"""
            SELECT m.MovimientoId,
                   ISNULL(Recibo,'') AS Recibo, Fecha,
                   ISNULL(Codigo,'')    AS Tienda,
                   ISNULL(Concepto,'') AS Concepto,
                   ISNULL(Grupo,'')    AS Grupo,
                   {string.Format(SqlEgresoSoles, "m", string.Format(SqlEsDolares, "m"))}   AS MontoS,
                   {string.Format(SqlEgresoDolares, "m", string.Format(SqlEsDolares, "m"))} AS MontoD,
                   CASE WHEN {string.Format(SqlEsDolares, "m")} = 1 THEN 'DOLARES' ELSE 'SOLES' END AS Moneda,
                   ISNULL(Afiliado,'') AS Afiliado,
                   ISNULL(Usuario,'')  AS Usuario,
                   FechaAnu            AS FechaAnulacion,
                   Reg,
                   UPPER(LTRIM(RTRIM(ISNULL(Op,'')))) AS Op,
                   a.AnuladoEl,
                   a.AnuladoPor,
                   a.MotivoAnulacion,
                   a.CuotasReabiertas,
                   a.PagosAnulados
            FROM dbo.Movimiento m
            -- Quién, cuándo y por qué (migración 039). Los anulados de antes no lo tienen: salen sin esos datos.
            OUTER APPLY (
                SELECT TOP 1 x.FechaRegistro AS AnuladoEl, x.Usuario AS AnuladoPor, x.Motivo AS MotivoAnulacion,
                       x.CuotasReabiertas, x.PagosAnulados
                FROM dbo.ReciboAnulacion x
                WHERE x.EmpresaId = m.EmpresaId AND x.MovimientoId = m.MovimientoId
                ORDER BY x.ReciboAnulacionId DESC
            ) a
            {where}
            -- Dentro del mismo día, el más reciente primero: la hora del registro (los anulados de antes no la tienen y van al final del día).
            ORDER BY COALESCE(FechaAnu, Fecha) DESC, a.AnuladoEl DESC, Recibo DESC;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await EsquemaFase2.AsegurarAsync(conn, ct);

        var filas = new List<(int Id, ReciboAnuladoDto Dato)>();
        await using (var cmd = new SqlCommand(sql, conn))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            if (fechaDesde.HasValue) cmd.Parameters.AddWithValue("@FechaDesde", fechaDesde.Value.Date);
            if (fechaHasta.HasValue) cmd.Parameters.AddWithValue("@FechaHasta", fechaHasta.Value.Date);

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                filas.Add((r.GetInt32(r.GetOrdinal("MovimientoId")), new ReciboAnuladoDto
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
                    Reg            = r.IsDBNull(r.GetOrdinal("Reg")) ? null : r.GetInt32(r.GetOrdinal("Reg")),
                    Op             = r.GetString(r.GetOrdinal("Op")),
                    FechaHoraAnulacion = r.IsDBNull(r.GetOrdinal("AnuladoEl")) ? null : r.GetDateTime(r.GetOrdinal("AnuladoEl")),
                    AnuladoPor     = r.IsDBNull(r.GetOrdinal("AnuladoPor")) ? null : r.GetString(r.GetOrdinal("AnuladoPor")),
                    Motivo         = r.IsDBNull(r.GetOrdinal("MotivoAnulacion")) ? null : r.GetString(r.GetOrdinal("MotivoAnulacion")),
                    CuotasReabiertas = r.IsDBNull(r.GetOrdinal("CuotasReabiertas")) ? null : r.GetInt32(r.GetOrdinal("CuotasReabiertas")),
                    PagosAnulados  = r.IsDBNull(r.GetOrdinal("PagosAnulados")) ? null : r.GetInt32(r.GetOrdinal("PagosAnulados")),
                }));
        }

        // Los meses que pagaba cada recibo de cobranza anulado (los egresos de caja no pagan cuotas).
        var meses = new Dictionary<int, List<CuotaDeReciboReporte>>();
        foreach (var trozo in filas.Where(f => f.Dato.Op == "I").Select(f => f.Id).Chunk(800))
            foreach (var (id, cuotas) in await LeerCuotasDeRecibosAsync(conn, empresaId, trozo, ct))
                meses[id] = cuotas;

        foreach (var (id, dato) in filas)
            dato.Periodo = EtiquetaMeses(meses.GetValueOrDefault(id));

        return filas.Select(f => f.Dato).ToList();
    }

    public async Task<IReadOnlyList<FechaVencimientoDto>> ObtenerFechasVencimientoAsync(
        int empresaId, int? diasAnticipacion, bool soloProximos, CancellationToken ct = default)
    {
        var dias = diasAnticipacion ?? 60;
        var hoy = HoraPeru.Hoy();

        var filtroFecha = soloProximos ? "\n              AND FechaFin <= @FechaLimite" : "";
        var sql = $"""
            SELECT LTRIM(RTRIM(ISNULL(Puesto,'')))  AS Tienda,
                   LTRIM(RTRIM(ISNULL(Nombre,'')))  AS Nombre,
                   ISNULL(PisoTexto,'')             AS Piso,
                   FechaFin                         AS FechaVen,
                   ISNULL(DNI,'')                   AS DNI,
                   ISNULL(Telefono,'')              AS Telefono,
                   ISNULL(Activo,'S')               AS Activo,
                   Reg                              AS Reg,
                   FechaInicio                      AS FechaInicio,
                   NumeroMeses                      AS Meses,
                   ISNULL(PagoMensual, 0)           AS PagoMensual,
                   ISNULL(Moneda,'')                AS Moneda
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
                Reg             = r.IsDBNull(r.GetOrdinal("Reg")) ? null : r.GetInt32(r.GetOrdinal("Reg")),
                FechaInicio     = r.IsDBNull(r.GetOrdinal("FechaInicio")) ? null : r.GetDateTime(r.GetOrdinal("FechaInicio")),
                Meses           = r.IsDBNull(r.GetOrdinal("Meses")) ? null : Convert.ToInt32(r.GetValue(r.GetOrdinal("Meses"))),
                PagoMensual     = r.IsDBNull(r.GetOrdinal("PagoMensual")) ? 0 : r.GetDecimal(r.GetOrdinal("PagoMensual")),
                Moneda          = r.GetString(r.GetOrdinal("Moneda")),
            });
        }
        return list;
    }

    /// <summary>
    /// «ALQUILERES» de FoxPro (fecha_ven): las cuotas de alquiler cuyo período vence dentro del
    /// horizonte elegido, con su importe por moneda. Toma las cuotas de la web (Movimiento) y los
    /// cargos heredados de CtaCte que todavía no tienen cuota.
    /// </summary>
    public async Task<IReadOnlyList<VencimientoAlquilerDto>> ObtenerVencimientosAlquilerAsync(
        int empresaId, int dias, bool incluirPagados, CancellationToken ct = default)
    {
        var hoy = HoraPeru.Hoy();
        var filtroPagados = incluirPagados ? "" : "\n              AND ISNULL(m.Estado, 0) = 0";
        var filtroPagadosCc = incluirPagados ? "" : "\n              AND cc.FechaCan IS NULL";

        var sql = $"""
            SELECT LTRIM(RTRIM(ISNULL(m.Codigo,'')))   AS Tienda,
                   LTRIM(RTRIM(ISNULL(m.Afiliado,''))) AS Nombre,
                   m.Reg                               AS Reg,
                   ISNULL(m.Mes,'')                    AS Mes,
                   m.Anno                              AS Anno,
                   ISNULL(m.FFinal, ISNULL(m.FechaVen1, m.Fecha)) AS FechaVen,
                   CASE WHEN {SqlMontos.EsDolares("m.Moneda")} = 0 THEN {SqlMontos.Cuota("m")} ELSE 0 END AS Soles,
                   CASE WHEN {SqlMontos.EsDolares("m.Moneda")} = 1 THEN {SqlMontos.Cuota("m")} ELSE 0 END AS Dolares,
                   CAST(ISNULL(m.Estado, 0) AS int)    AS Pagado
            FROM dbo.Movimiento m
            WHERE m.EmpresaId = @EmpresaId
              AND m.Op = 'I' AND m.Serie IS NULL AND m.Mes IS NOT NULL
              AND UPPER(LTRIM(RTRIM(ISNULL(m.Grupo,'')))) = 'ALQUILER'
              AND ISNULL(m.FFinal, ISNULL(m.FechaVen1, m.Fecha)) BETWEEN @Hoy AND @Limite{filtroPagados}

            UNION ALL

            SELECT LTRIM(RTRIM(ISNULL(cc.Puesto,'')))  AS Tienda,
                   LTRIM(RTRIM(ISNULL(cc.Nombre,'')))  AS Nombre,
                   cc.Reg                              AS Reg,
                   ISNULL(cc.Mes,'')                   AS Mes,
                   cc.Anno                             AS Anno,
                   ISNULL(cc.FFinal, cc.FechaVen)      AS FechaVen,
                   CASE WHEN {SqlMontos.EsDolares("cc.Moneda")} = 0 THEN ISNULL(cc.MontoD, 0) ELSE 0 END AS Soles,
                   CASE WHEN {SqlMontos.EsDolares("cc.Moneda")} = 1 THEN ISNULL(cc.MontoD, 0) ELSE 0 END AS Dolares,
                   CASE WHEN cc.FechaCan IS NULL THEN 0 ELSE 1 END AS Pagado
            FROM dbo.CtaCte cc
            WHERE cc.EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(ISNULL(cc.Grupo,'')))) = 'ALQUILER'
              AND ISNULL(cc.FFinal, cc.FechaVen) BETWEEN @Hoy AND @Limite{filtroPagadosCc}
              AND NOT EXISTS (SELECT 1 FROM dbo.Movimiento m2
                              WHERE m2.EmpresaId = cc.EmpresaId AND m2.Op = 'I' AND m2.Serie IS NULL
                                AND m2.Codigo = cc.Puesto AND ISNULL(m2.Reg, -1) = ISNULL(cc.Reg, -1)
                                AND m2.Mes = cc.Mes AND m2.Anno = cc.Anno
                                AND UPPER(LTRIM(RTRIM(ISNULL(m2.Grupo,'')))) = 'ALQUILER')

            ORDER BY FechaVen, Tienda;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 60 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.Add("@Hoy", System.Data.SqlDbType.Date).Value = hoy;
        cmd.Parameters.Add("@Limite", System.Data.SqlDbType.Date).Value = hoy.AddDays(dias);

        var list = new List<VencimientoAlquilerDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            DateTime? fv = r.IsDBNull(r.GetOrdinal("FechaVen")) ? null : r.GetDateTime(r.GetOrdinal("FechaVen"));
            var mes = r.GetString(r.GetOrdinal("Mes")).Trim();
            var anno = r.IsDBNull(r.GetOrdinal("Anno")) ? (int?)null : r.GetInt32(r.GetOrdinal("Anno"));
            list.Add(new VencimientoAlquilerDto
            {
                Tienda = r.GetString(r.GetOrdinal("Tienda")),
                Nombre = r.GetString(r.GetOrdinal("Nombre")),
                Reg = r.IsDBNull(r.GetOrdinal("Reg")) ? null : r.GetInt32(r.GetOrdinal("Reg")),
                Periodo = NombrePeriodo(mes, anno),
                FechaVencimiento = fv,
                DiasRestantes = fv.HasValue ? (int)(fv.Value - hoy).TotalDays : 0,
                Soles = r.GetDecimal(r.GetOrdinal("Soles")),
                Dolares = r.GetDecimal(r.GetOrdinal("Dolares")),
                Pagado = r.GetInt32(r.GetOrdinal("Pagado")) == 1,
            });
        }
        return list;
    }

    private static readonly string[] MesesNombre =
    [
        "ENERO", "FEBRERO", "MARZO", "ABRIL", "MAYO", "JUNIO",
        "JULIO", "AGOSTO", "SETIEMBRE", "OCTUBRE", "NOVIEMBRE", "DICIEMBRE",
    ];

    /// <summary>«09» + 2026 → «SETIEMBRE 2026»; si el mes ya viene con nombre se respeta.</summary>
    private static string NombrePeriodo(string mes, int? anno)
    {
        var texto = int.TryParse(mes, out var n) && n is >= 1 and <= 12 ? MesesNombre[n - 1] : mes;
        return anno.HasValue ? $"{texto} {anno}".Trim() : texto;
    }

    public async Task<IReadOnlyList<DetalleGastoDto>> ObtenerDetalleGastosAsync(
        int empresaId, DateTime? fechaDesde, DateTime? fechaHasta, CancellationToken ct = default)
    {
        var where = "WHERE EmpresaId = @EmpresaId AND UPPER(ISNULL(Op,'')) = 'E'";
        if (fechaDesde.HasValue) where += " AND Fecha >= @FechaDesde";
        if (fechaHasta.HasValue) where += " AND Fecha <= @FechaHasta";

        // Cada importe en su moneda: la pantalla de Gastos grababa «Dólares» con el importe
        // en MontoS y aquí se sumaba como soles.
        var esDol = string.Format(SqlEsDolares, "m");
        var sql = $"""
            SELECT ISNULL(Recibo,'')    AS Recibo,
                   Fecha,
                   ISNULL(Documento,'') AS Documento,
                   ISNULL(Afiliado,'')  AS Afiliado,
                   ISNULL(DNI,'')       AS DNI,
                   ISNULL(Concepto,'')  AS Concepto,
                   UPPER(LTRIM(RTRIM(ISNULL(Grupo,'')))) AS Grupo,
                   {string.Format(SqlEgresoSoles, "m", esDol)}   AS MontoS,
                   {string.Format(SqlEgresoDolares, "m", esDol)} AS MontoD,
                   CASE WHEN {esDol} = 1 THEN 'DOLARES' ELSE 'SOLES' END AS Moneda,
                   Obs,
                   ISNULL(Usuario,'')   AS Usuario
            FROM dbo.Movimiento m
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
                Grupo    = r.GetString(r.GetOrdinal("Grupo")),
                MontoS   = r.GetDecimal(r.GetOrdinal("MontoS")),
                MontoD   = r.GetDecimal(r.GetOrdinal("MontoD")),
                Moneda   = r.GetString(r.GetOrdinal("Moneda")),
                Obs      = r.IsDBNull(r.GetOrdinal("Obs")) ? null : r.GetString(r.GetOrdinal("Obs")),
                Usuario  = r.GetString(r.GetOrdinal("Usuario")),
            });
        return list;
    }

    public async Task<IReadOnlyList<DeudaMantenimientoDto>> ObtenerDeudasMantenimientoAsync(
        int empresaId, string? piso, bool incluirPorVencer, CancellationToken ct = default)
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

        // Solo lo vencido, como Deudores (FoxPro: F_FINAL < DATE()). Antes contaba también lo
        // generado que aún no vence; con incluirPorVencer se vuelve a ver todo.
        var cuotaVencida = incluirPorVencer ? "1 = 1" : SqlVencimiento.CuotaVencida("m");
        var cargoVencido = incluirPorVencer ? "1 = 1" : SqlVencimiento.CargoVencido("cc");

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
                      AND {cuotaVencida}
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
                  AND {cargoVencido}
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
                ISNULL({SqlBanderas.MantenimientoDe("p", "bf")},'PENDIENTE') AS Concepto,
                NULL                                            AS FechaVencimiento
            FROM dbo.PadronActivo p
            LEFT JOIN dbo.Inquilino inq ON inq.InquilinoId = p.InquilinoId
            LEFT JOIN Cargos      c  ON c.Puesto  = LTRIM(RTRIM(p.Puesto)) AND c.Reg  = p.Reg
            LEFT JOIN Cuotas      q  ON q.Puesto  = LTRIM(RTRIM(p.Puesto)) AND q.Reg  = p.Reg
            LEFT JOIN PagosLibres pl ON pl.Puesto = LTRIM(RTRIM(p.Puesto)) AND pl.Reg = p.Reg
            {SqlBanderas.Resumen("p", "bf")}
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
        var where = "WHERE EmpresaId = @EmpresaId AND Op = 'EC' AND ISNULL(Estado,1) <> 0 AND FechaAnu IS NULL";
        if (fechaDesde.HasValue)                    where += " AND Fecha >= @FechaDesde";
        if (fechaHasta.HasValue)                    where += " AND Fecha <= @FechaHasta";
        if (!string.IsNullOrWhiteSpace(concepto))   where += " AND Concepto = @Concepto";

        // El importe va en la columna de su moneda: los egresos en dólares se grababan en
        // MontoS y este reporte los sumaba como soles.
        var esDol = string.Format(SqlEsDolares, "m");
        var sql = $"""
            SELECT ISNULL(Recibo,'')    AS Recibo,
                   Fecha,
                   ISNULL(Op,'')        AS Op,
                   ISNULL(Codigo,'')    AS Tienda,
                   ISNULL(Concepto,'') AS Concepto,
                   ISNULL(Grupo,'')    AS Grupo,
                   {string.Format(SqlEgresoSoles, "m", esDol)}   AS MontoS,
                   {string.Format(SqlEgresoDolares, "m", esDol)} AS MontoD,
                   CASE WHEN {esDol} = 1 THEN 'DOLARES' ELSE 'SOLES' END AS Moneda,
                   Obs,
                   ISNULL(Afiliado,'') AS Afiliado,
                   ISNULL(Usuario,'')  AS Usuario
            FROM dbo.Movimiento m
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

    /// <summary>
    /// P-10 (AI-1, AE-2): un año entero o, si llegan las dos fechas, un rango libre (una quincena o varios años).
    /// </summary>
    private static string FiltroAnioORango(string columna, DateTime? desde, DateTime? hasta) =>
        desde is not null && hasta is not null
            ? $"{columna} >= @Desde AND {columna} < DATEADD(day, 1, @Hasta)"
            : $"YEAR({columna}) = @Anio";

    private static void ParametrosRango(SqlCommand cmd, DateTime? desde, DateTime? hasta)
    {
        if (desde is null || hasta is null) return;
        cmd.Parameters.Add("@Desde", System.Data.SqlDbType.Date).Value = desde.Value.Date;
        cmd.Parameters.Add("@Hasta", System.Data.SqlDbType.Date).Value = hasta.Value.Date;
    }

    public async Task<DeudaCobranzaAnualDto> ObtenerDeudaCobranzaAnualAsync(
        int empresaId, int anio, string? tienda, int? reg, string? grupo, CancellationToken ct = default)
    {
        // Las cuotas como las lee Cobranza: movimiento sin serie con mes, no anulado; lo cobrado de PagoCuota y lo rebajado
        // de DescuentoCuota (sin anulados). La moneda es la de la cuota: soles y dólares nunca se suman.
        const string filtroCuota = """
              AND (@Tienda IS NULL OR LTRIM(RTRIM(m.Codigo)) = @Tienda)
              AND (@Reg IS NULL OR m.Reg = @Reg)
              AND (@Grupo IS NULL OR UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))) = @Grupo)
            """;
        const string concepto = "UPPER(LTRIM(RTRIM(COALESCE(NULLIF(LTRIM(RTRIM(m.Concepto)), ''), m.Grupo, ''))))";
        const string moneda = "CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(m.Moneda, 'SOLES')))) IN ('DOLARES','ME','DOLAR','USD','US$') THEN 'DOLARES' ELSE 'SOLES' END";

        var sqlCuotas = $"""
            SELECT m.MovimientoId,
                   LTRIM(RTRIM(ISNULL(m.Codigo, '')))                         AS Tienda,
                   m.Reg,
                   NULLIF(LTRIM(RTRIM(ISNULL(m.Afiliado, ''))), '')           AS Inquilino,
                   TRY_CAST(m.Mes AS int)                                     AS Mes,
                   TRY_CAST(m.Anno AS int)                                    AS Anno,
                   UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, ''))))                   AS Grupo,
                   {concepto}                                                 AS Concepto,
                   {moneda}                                                   AS Moneda,
                   {SqlVencimiento.FechaVencimientoCuota("m")}                AS Vence,
                   CAST({SqlMontos.Cuota("m")} AS decimal(18,2))              AS Importe,
                   CAST(ISNULL(pc.Pagado, 0) AS decimal(18,2))                AS Pagado,
                   CAST(ISNULL(dc.Descontado, 0) AS decimal(18,2))            AS Descontado,
                   pc.UltimoPago,
                   (SELECT STRING_AGG(x.Recibo, ', ') FROM (
                        SELECT DISTINCT LTRIM(RTRIM(p.Recibo)) AS Recibo FROM dbo.PagoCuota p
                        WHERE p.EmpresaId = m.EmpresaId AND p.CuotaId = m.MovimientoId AND p.Anulado = 0) x) AS Recibos,
                   CAST(CASE WHEN ISNULL(m.Estado, 0) = 1 THEN 1 ELSE 0 END AS bit) AS Cancelada
            FROM dbo.Movimiento m
            OUTER APPLY (
                SELECT SUM(x.Monto) AS Pagado, MAX(x.Fecha) AS UltimoPago FROM dbo.PagoCuota x
                WHERE x.EmpresaId = m.EmpresaId AND x.CuotaId = m.MovimientoId AND x.Anulado = 0
            ) pc
            OUTER APPLY (
                SELECT SUM(d.Descuento) AS Descontado FROM dbo.DescuentoCuota d
                WHERE d.EmpresaId = m.EmpresaId AND d.CuotaId = m.MovimientoId AND d.Anulado = 0
            ) dc
            WHERE m.EmpresaId = @EmpresaId AND m.Op = 'I' AND m.Serie IS NULL AND m.Mes IS NOT NULL AND m.FechaAnu IS NULL
              AND TRY_CAST(m.Anno AS int) = @Anio
            {filtroCuota}
            ORDER BY LTRIM(RTRIM(m.Codigo)), m.Reg, TRY_CAST(m.Mes AS int), Grupo, Concepto, m.MovimientoId;
            """;

        // Lo que entró a caja en cada mes del año por concepto (la fecha del pago, sea de la cuota que sea).
        var sqlCaja = $"""
            SELECT MONTH(pc.Fecha)                            AS Mes,
                   UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, ''))))   AS Grupo,
                   {concepto}                                 AS Concepto,
                   {moneda}                                   AS Moneda,
                   CAST(SUM(pc.Monto) AS decimal(18,2))       AS Monto
            FROM dbo.PagoCuota pc
            JOIN dbo.Movimiento m ON m.MovimientoId = pc.CuotaId AND m.EmpresaId = pc.EmpresaId
            WHERE pc.EmpresaId = @EmpresaId AND pc.Anulado = 0 AND YEAR(pc.Fecha) = @Anio
            {filtroCuota}
            GROUP BY MONTH(pc.Fecha), UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))), {concepto}, {moneda};
            """;

        void Parametros(SqlParameterCollection p)
        {
            p.AddWithValue("@EmpresaId", empresaId);
            p.AddWithValue("@Anio", anio);
            p.Add("@Tienda", System.Data.SqlDbType.NVarChar, 20).Value = (object?)tienda ?? DBNull.Value;
            p.Add("@Reg", System.Data.SqlDbType.Int).Value = (object?)reg ?? DBNull.Value;
            p.Add("@Grupo", System.Data.SqlDbType.NVarChar, 20).Value = (object?)grupo ?? DBNull.Value;
        }

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);

        var cuotas = new List<DeudaCobranzaCuotaDto>();
        await using (var cmd = new SqlCommand(sqlCuotas, conn) { CommandTimeout = 90 })
        {
            Parametros(cmd.Parameters);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var importe = r.GetDecimal(10);
                var pagado = r.GetDecimal(11);
                var descontado = r.GetDecimal(12);
                var saldo = Math.Max(0m, importe - pagado - descontado);
                var cancelada = r.GetBoolean(15) || saldo <= 0.005m;
                cuotas.Add(new DeudaCobranzaCuotaDto
                {
                    CuotaId = r.GetInt32(0),
                    Tienda = r.GetString(1),
                    Reg = r.IsDBNull(2) ? null : Convert.ToInt32(r.GetValue(2)),
                    Inquilino = r.IsDBNull(3) ? null : r.GetString(3),
                    Mes = r.IsDBNull(4) ? 0 : r.GetInt32(4),
                    Anno = r.IsDBNull(5) ? anio : r.GetInt32(5),
                    Grupo = r.GetString(6),
                    Concepto = r.GetString(7),
                    Moneda = r.GetString(8),
                    Vence = r.IsDBNull(9) ? null : r.GetDateTime(9),
                    Importe = importe,
                    Pagado = pagado,
                    Descontado = descontado,
                    Saldo = cancelada ? 0m : saldo,
                    Recibos = r.IsDBNull(14) ? null : r.GetString(14),
                    FechaCancelacion = cancelada && !r.IsDBNull(13) ? r.GetDateTime(13) : null,
                });
            }
        }

        var caja = new Dictionary<(int, string, string, string), decimal>();
        await using (var cmd = new SqlCommand(sqlCaja, conn) { CommandTimeout = 90 })
        {
            Parametros(cmd.Parameters);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                caja[(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3))] = r.GetDecimal(4);
        }

        var claves = cuotas.Select(c => (c.Mes, c.Grupo, c.Concepto, c.Moneda)).Concat(caja.Keys).Distinct();
        var meses = claves
            .Select(k =>
            {
                var delMes = cuotas.Where(c => (c.Mes, c.Grupo, c.Concepto, c.Moneda) == k).ToList();
                return new DeudaCobranzaMesDto
                {
                    Mes = k.Item1,
                    Grupo = k.Item2,
                    Concepto = k.Item3,
                    Moneda = k.Item4,
                    Cuotas = delMes.Count,
                    Generado = delMes.Sum(c => c.Importe),
                    Descontado = delMes.Sum(c => c.Descontado),
                    Cobrado = delMes.Sum(c => c.Pagado),
                    Saldo = delMes.Sum(c => c.Saldo),
                    CobradoEnElMes = caja.GetValueOrDefault(k),
                };
            })
            .OrderBy(x => x.Mes).ThenBy(x => x.Grupo).ThenBy(x => x.Concepto).ThenBy(x => x.Moneda)
            .ToList();

        return new DeudaCobranzaAnualDto
        {
            Anio = anio,
            Tienda = tienda,
            Reg = reg,
            Grupo = grupo,
            Meses = meses,
            // El detalle cuota por cuota solo para una tienda (para toda la galería serían miles de filas).
            Cuotas = tienda is null ? [] : cuotas,
        };
    }

    public async Task<IReadOnlyList<AcumuladoMesDto>> ObtenerAcumuladoIngresosAsync(
        int empresaId, int anio, CancellationToken ct = default, DateTime? desde = null, DateTime? hasta = null)
    {
        var filtroFecha = FiltroAnioORango("m.Fecha", desde, hasta);
        // Solo recibos (Op I con Serie; las cuotas pendientes son cargos, no ingresos) y sin anular, con
        // la regla de la Caja. Los importes salen de la regla única de SqlMontos: el recibo en dólares
        // pagado en soles suma sus soles (antes sumaba sus dólares y el mes no cuadraba con la Caja ni
        // con el tablero, I-01). Sus dólares van aparte, como dato, en DolaresEnSoles.
        var sql = $"""
            SELECT
                YEAR(m.Fecha)                                   AS Anio,
                MONTH(m.Fecha)                                  AS Mes,
                UPPER(LTRIM(RTRIM(ISNULL(m.Grupo,''))))         AS Grupo,
                SUM({SqlMontos.IngresoSoles("m")})              AS TotalSoles,
                SUM({SqlMontos.IngresoDolares("m")})            AS TotalDolares,
                SUM({SqlMontos.DolaresCobradosEnSoles("m")})    AS DolaresEnSoles,
                COUNT(*)                                        AS Cantidad
            FROM dbo.Movimiento m
            WHERE m.EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(m.Op))) = 'I'
              AND m.Serie IS NOT NULL
              AND {SqlMontos.ReciboAnulado("m")} = 0
              AND {filtroFecha}
            GROUP BY YEAR(m.Fecha), MONTH(m.Fecha), UPPER(LTRIM(RTRIM(ISNULL(m.Grupo,''))))
            ORDER BY Mes, Grupo;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Anio", anio);
        ParametrosRango(cmd, desde, hasta);

        var list = new List<AcumuladoMesDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new AcumuladoMesDto
            {
                Anio           = r.GetInt32(r.GetOrdinal("Anio")),
                Mes            = r.GetInt32(r.GetOrdinal("Mes")),
                Grupo          = r.GetString(r.GetOrdinal("Grupo")),
                TotalSoles     = r.GetDecimal(r.GetOrdinal("TotalSoles")),
                TotalDolares   = r.GetDecimal(r.GetOrdinal("TotalDolares")),
                DolaresEnSoles = r.GetDecimal(r.GetOrdinal("DolaresEnSoles")),
                Cantidad       = r.GetInt32(r.GetOrdinal("Cantidad")),
            });
        return list;
    }


    /// <summary>
    /// Egresos del año agrupados por concepto, como el «Acumulado de Egresos» de FoxPro, que
    /// subtotaliza por CONCEPTO: sirve para rendir cuentas de los retiros y de cada gasto fijo.
    /// </summary>
    public async Task<IReadOnlyList<AcumuladoConceptoDto>> ObtenerAcumuladoEgresosConceptoAsync(
        int empresaId, int anio, string? grupo, CancellationToken ct = default, DateTime? desde = null, DateTime? hasta = null)
    {
        var filtroFecha = FiltroAnioORango("Fecha", desde, hasta);
        var esDol = string.Format(SqlEsDolares, "m");
        var filtroGrupo = grupo is null ? "" : "\n              AND UPPER(LTRIM(RTRIM(ISNULL(Grupo,'')))) = @Grupo";
        var sql = $"""
            SELECT LTRIM(RTRIM(ISNULL(Concepto,'(sin concepto)')))  AS Concepto,
                   UPPER(LTRIM(RTRIM(ISNULL(Grupo,''))))            AS Grupo,
                   SUM({string.Format(SqlEgresoSoles, "m", esDol)})   AS TotalSoles,
                   SUM({string.Format(SqlEgresoDolares, "m", esDol)}) AS TotalDolares,
                   COUNT(*)                                          AS Cantidad
            FROM dbo.Movimiento m
            WHERE EmpresaId = @EmpresaId
              AND Op IN ('EC','E')
              AND ISNULL(Estado, 1) <> 0
              AND FechaAnu IS NULL
              AND {filtroFecha}{filtroGrupo}
            GROUP BY LTRIM(RTRIM(ISNULL(Concepto,'(sin concepto)'))), UPPER(LTRIM(RTRIM(ISNULL(Grupo,''))))
            ORDER BY SUM({string.Format(SqlEgresoSoles, "m", esDol)}) DESC, Concepto;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Anio", anio);
        ParametrosRango(cmd, desde, hasta);
        if (grupo is not null) cmd.Parameters.AddWithValue("@Grupo", grupo.ToUpperInvariant());

        var list = new List<AcumuladoConceptoDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new AcumuladoConceptoDto
            {
                Concepto     = r.GetString(r.GetOrdinal("Concepto")),
                Grupo        = r.GetString(r.GetOrdinal("Grupo")),
                TotalSoles   = r.GetDecimal(r.GetOrdinal("TotalSoles")),
                TotalDolares = r.GetDecimal(r.GetOrdinal("TotalDolares")),
                Cantidad     = r.GetInt32(r.GetOrdinal("Cantidad")),
            });
        return list;
    }

    public async Task<IReadOnlyList<AcumuladoMesDto>> ObtenerAcumuladoEgresosAsync(
        int empresaId, int anio, CancellationToken ct = default, DateTime? desde = null, DateTime? hasta = null)
    {
        var filtroFecha = FiltroAnioORango("Fecha", desde, hasta);
        // Sin anulados (antes contaban porque el anulado dejaba el importe en 0; ahora lo
        // conserva) y cada importe en su moneda.
        var esDol = string.Format(SqlEsDolares, "m");
        var sql = $"""
            SELECT
                YEAR(Fecha)              AS Anio,
                MONTH(Fecha)             AS Mes,
                ISNULL(Grupo,'')         AS Grupo,
                SUM({string.Format(SqlEgresoSoles, "m", esDol)})   AS TotalSoles,
                SUM({string.Format(SqlEgresoDolares, "m", esDol)}) AS TotalDolares,
                COUNT(*)                 AS Cantidad
            FROM dbo.Movimiento m
            WHERE EmpresaId = @EmpresaId
              AND Op IN ('EC','E')
              AND ISNULL(Estado, 1) <> 0
              AND FechaAnu IS NULL
              AND {filtroFecha}
            GROUP BY YEAR(Fecha), MONTH(Fecha), ISNULL(Grupo,'')
            ORDER BY Mes, ISNULL(Grupo,'');
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Anio", anio);
        ParametrosRango(cmd, desde, hasta);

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
