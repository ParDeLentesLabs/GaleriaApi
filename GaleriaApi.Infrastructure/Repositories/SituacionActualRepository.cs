using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>
/// Situación Actual calculada al consultarla, contrato por contrato (tienda + Reg), desde las cuotas
/// y los recibos, como FoxPro la recalculaba al abrir la pantalla (padron.Form1.Init). La tabla
/// dbo.SituacionActual se sigue escribiendo por compatibilidad, pero ya no se lee: sus cifras casi
/// nunca se actualizaban y mezclaban el alquiler con el mantenimiento.
/// </summary>
public sealed class SituacionActualRepository : BaseRepository, ISituacionActualRepository
{
    /// <summary>Contratos que FoxPro mostraba: activos y con inquilino (padron activo&lt;&gt;"N", nombre&lt;&gt;"LIBRE").</summary>
    private const string FiltroVigentes = """
        ISNULL(p.Activo, '') <> 'N'
        AND UPPER(LTRIM(RTRIM(ISNULL(p.Nombre, '')))) <> 'LIBRE'
        AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) <> 'LIBRE'
        AND UPPER(LTRIM(RTRIM(ISNULL(p.EstadoContrato, '')))) NOT IN ('LIBRE', 'ANULADO')
        """;

    public SituacionActualRepository(IConfiguration configuration) : base(configuration)
    {
    }

    public Task<IReadOnlyList<SituacionActual>> ListarPorEmpresaAsync(int empresaId, CancellationToken cancellationToken = default)
        => CalcularAsync(empresaId, FiltroVigentes, _ => { }, cancellationToken);

    public Task<IReadOnlyList<SituacionActual>> ListarRelacionPadronAsync(int empresaId, CancellationToken cancellationToken = default)
        => CalcularAsync(empresaId, FiltroVigentes, _ => { }, cancellationToken);

    public Task<IReadOnlyList<SituacionActual>> ListarPorTiendaAsync(int empresaId, string tienda, CancellationToken cancellationToken = default)
    {
        var t = tienda.Trim();
        int? numero = int.TryParse(t, out var n) ? n : null;
        return CalcularAsync(
            empresaId,
            FiltroVigentes + """

                AND (LTRIM(RTRIM(p.Puesto)) = @Tienda
                     OR (@TiendaNumero IS NOT NULL AND TRY_CAST(LTRIM(RTRIM(p.Puesto)) AS int) = @TiendaNumero))
                """,
            ps =>
            {
                ps.AddWithValue("@Tienda", t);
                ps.AddWithValue("@TiendaNumero", (object?)numero ?? DBNull.Value);
            },
            cancellationToken);
    }

    /// <summary>Un contrato concreto, aunque esté inactivo: es lo que se pide al elegir un Reg.</summary>
    public Task<IReadOnlyList<SituacionActual>> ListarPorRegAsync(int empresaId, int reg, CancellationToken cancellationToken = default)
        => CalcularAsync(empresaId, "p.Reg = @Reg", ps => ps.AddWithValue("@Reg", reg), cancellationToken);

    /// <summary>Los contratos pedidos, activos o no (historial).</summary>
    public Task<IReadOnlyList<SituacionActual>> ListarPorPadronIdsAsync(
        int empresaId, IReadOnlyCollection<int> padronIds, CancellationToken cancellationToken = default)
    {
        if (padronIds.Count == 0)
        {
            return Task.FromResult<IReadOnlyList<SituacionActual>>([]);
        }

        // Son enteros: van en la consulta sin riesgo y sin el límite de parámetros.
        var lista = string.Join(",", padronIds.Distinct());
        return CalcularAsync(empresaId, $"p.PadronId IN ({lista})", _ => { }, cancellationToken);
    }

    public async Task<HistorialContratos?> ObtenerHistorialAsync(int empresaId, int padronId, CancellationToken cancellationToken = default)
    {
        await using var conn = CreateConnection();
        await conn.OpenAsync(cancellationToken);
        await EsquemaFase2.AsegurarAsync(conn, cancellationToken);

        // 1. El contrato consultado y su cliente.
        string tienda, nombre;
        string? dni, ruc;
        int? inquilinoId;
        await using (var cmd = new SqlCommand("""
            SELECT LTRIM(RTRIM(p.Puesto)),
                   COALESCE(NULLIF(LTRIM(RTRIM(i.Nombre)), ''), LTRIM(RTRIM(p.Nombre)), ''),
                   COALESCE(NULLIF(LTRIM(RTRIM(p.DNI)), ''), NULLIF(LTRIM(RTRIM(i.Dni)), '')),
                   COALESCE(NULLIF(LTRIM(RTRIM(p.RUC)), ''), NULLIF(LTRIM(RTRIM(i.Ruc)), '')),
                   p.InquilinoId
            FROM dbo.Padron p
            LEFT JOIN dbo.Inquilino i ON i.InquilinoId = p.InquilinoId
            WHERE p.PadronId = @PadronId AND p.EmpresaId = @EmpresaId AND p.BorradoLogico = 0;
            """, conn))
        {
            cmd.Parameters.AddWithValue("@PadronId", padronId);
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            if (!await r.ReadAsync(cancellationToken))
            {
                return null;
            }

            tienda = r.GetString(0);
            nombre = r.GetString(1);
            dni = r.IsDBNull(2) ? null : r.GetString(2);
            ruc = r.IsDBNull(3) ? null : r.GetString(3);
            inquilinoId = r.IsDBNull(4) ? null : r.GetInt32(4);
        }

        // 2. Sus contratos (por documento, ficha o, sin nada de eso, por nombre) y los de su tienda.
        var relacion = new Dictionary<int, (bool MismoCliente, bool MismaTienda)>();
        await using (var cmd = new SqlCommand("""
            SELECT p.PadronId,
                   CASE WHEN (@Dni IS NOT NULL AND COALESCE(NULLIF(LTRIM(RTRIM(p.DNI)), ''), NULLIF(LTRIM(RTRIM(i.Dni)), '')) = @Dni)
                          OR (@Ruc IS NOT NULL AND COALESCE(NULLIF(LTRIM(RTRIM(p.RUC)), ''), NULLIF(LTRIM(RTRIM(i.Ruc)), '')) = @Ruc)
                          OR (@InquilinoId IS NOT NULL AND p.InquilinoId = @InquilinoId)
                          OR (@Dni IS NULL AND @Ruc IS NULL AND @InquilinoId IS NULL
                              AND UPPER(COALESCE(NULLIF(LTRIM(RTRIM(i.Nombre)), ''), LTRIM(RTRIM(p.Nombre)), '')) = UPPER(@Nombre))
                        THEN 1 ELSE 0 END,
                   CASE WHEN LTRIM(RTRIM(p.Puesto)) = @Tienda THEN 1 ELSE 0 END
            FROM dbo.Padron p
            LEFT JOIN dbo.Inquilino i ON i.InquilinoId = p.InquilinoId
            WHERE p.EmpresaId = @EmpresaId
              AND p.BorradoLogico = 0
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Nombre, '')))) <> 'LIBRE'
              AND (LTRIM(RTRIM(p.Puesto)) = @Tienda
                   OR (@Dni IS NOT NULL AND COALESCE(NULLIF(LTRIM(RTRIM(p.DNI)), ''), NULLIF(LTRIM(RTRIM(i.Dni)), '')) = @Dni)
                   OR (@Ruc IS NOT NULL AND COALESCE(NULLIF(LTRIM(RTRIM(p.RUC)), ''), NULLIF(LTRIM(RTRIM(i.Ruc)), '')) = @Ruc)
                   OR (@InquilinoId IS NOT NULL AND p.InquilinoId = @InquilinoId)
                   OR (@Dni IS NULL AND @Ruc IS NULL AND @InquilinoId IS NULL
                       AND UPPER(COALESCE(NULLIF(LTRIM(RTRIM(i.Nombre)), ''), LTRIM(RTRIM(p.Nombre)), '')) = UPPER(@Nombre)));
            """, conn))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@Tienda", tienda);
            cmd.Parameters.AddWithValue("@Nombre", nombre);
            cmd.Parameters.AddWithValue("@Dni", (object?)dni ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Ruc", (object?)ruc ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@InquilinoId", (object?)inquilinoId ?? DBNull.Value);
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                relacion[r.GetInt32(0)] = (r.GetInt32(1) == 1, r.GetInt32(2) == 1);
            }
        }
        relacion[padronId] = (true, true);

        // 3. Renovaciones que tocan a esos contratos.
        var renovaciones = new List<(int Anterior, int? RegAnterior, int Nuevo, int? RegNuevo, DateTime Fecha, string? Usuario)>();
        var ids = string.Join(",", relacion.Keys);
        await using (var cmd = new SqlCommand($"""
            SELECT PadronAnteriorId, RegAnterior, PadronNuevoId, RegNuevo, FechaRegistro, Usuario
            FROM dbo.ContratoRenovacion
            WHERE EmpresaId = @EmpresaId
              AND (PadronAnteriorId IN ({ids}) OR PadronNuevoId IN ({ids}));
            """, conn))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                renovaciones.Add((
                    r.GetInt32(0),
                    r.IsDBNull(1) ? null : r.GetInt32(1),
                    r.GetInt32(2),
                    r.IsDBNull(3) ? null : r.GetInt32(3),
                    r.GetDateTime(4),
                    r.IsDBNull(5) ? null : r.GetString(5)));
            }
        }

        // 4. Memorándums que se le enviaron.
        var memos = new List<MemorandumRecibido>();
        await using (var cmd = new SqlCommand("""
            SELECT e.MemorandumEmisionId, e.Tipo, e.Numero, e.Fecha, e.Periodo, c.Tiendas, c.TotalSoles, c.TotalDolares
            FROM dbo.MemorandumCarta c
            JOIN dbo.MemorandumEmision e ON e.MemorandumEmisionId = c.MemorandumEmisionId
            WHERE c.EmpresaId = @EmpresaId AND c.Clave = @Clave
            ORDER BY e.Fecha DESC, e.MemorandumEmisionId DESC;
            """, conn))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@Clave", MemorandumCartas.ClaveInquilino(inquilinoId, dni, ruc, nombre));
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                memos.Add(new MemorandumRecibido
                {
                    MemorandumEmisionId = r.GetInt32(0),
                    Tipo = r.GetString(1),
                    Numero = r.GetString(2),
                    Fecha = r.GetDateTime(3),
                    Periodo = r.IsDBNull(4) ? null : r.GetString(4),
                    Tiendas = r.IsDBNull(5) ? null : r.GetString(5),
                    TotalSoles = r.GetDecimal(6),
                    TotalDolares = r.GetDecimal(7),
                });
            }
        }

        var situaciones = await ListarPorPadronIdsAsync(empresaId, relacion.Keys.ToList(), cancellationToken);

        var contratos = situaciones
            .Select(s =>
            {
                var (mismoCliente, mismaTienda) = relacion.TryGetValue(s.PadronId, out var rel) ? rel : (false, false);
                var desde = renovaciones.FirstOrDefault(x => x.Nuevo == s.PadronId);
                var hacia = renovaciones.FirstOrDefault(x => x.Anterior == s.PadronId);
                return new ContratoHistorial
                {
                    Situacion = s,
                    MismoCliente = mismoCliente,
                    MismaTienda = mismaTienda,
                    RenovadoDesdePadronId = desde.Nuevo == s.PadronId ? desde.Anterior : null,
                    RenovadoDesdeReg = desde.Nuevo == s.PadronId ? desde.RegAnterior : null,
                    FechaRenovacion = desde.Nuevo == s.PadronId ? desde.Fecha + HoraPeru.Desfase : null,
                    UsuarioRenovacion = desde.Nuevo == s.PadronId ? desde.Usuario : null,
                    RenovadoEnPadronId = hacia.Anterior == s.PadronId ? hacia.Nuevo : null,
                    RenovadoEnReg = hacia.Anterior == s.PadronId ? hacia.RegNuevo : null,
                };
            })
            .OrderByDescending(c => c.Situacion.FechaInicio ?? DateTime.MinValue)
            .ThenByDescending(c => c.Situacion.Reg)
            .ToList();

        return new HistorialContratos
        {
            PadronId = padronId,
            Tienda = tienda,
            Nombre = nombre,
            Dni = dni,
            Ruc = ruc,
            Contratos = contratos,
            Memorandums = memos,
        };
    }

    /// <summary>
    /// Lee los contratos del filtro con sus cuotas, recibos y cargos de mantenimiento, y calcula la
    /// situación de cada uno. <paramref name="filtro"/> es SQL sobre dbo.Padron (alias p).
    /// </summary>
    private async Task<IReadOnlyList<SituacionActual>> CalcularAsync(
        int empresaId,
        string filtro,
        Action<SqlParameterCollection> parametros,
        CancellationToken cancellationToken)
    {
        var sql = $"""
            SET NOCOUNT ON;
            IF OBJECT_ID('tempdb..#c') IS NOT NULL DROP TABLE #c;

            SELECT p.PadronId,
                   LTRIM(RTRIM(p.Puesto))                                                        AS Tienda,
                   p.Reg,
                   COALESCE(NULLIF(LTRIM(RTRIM(i.Nombre)), ''), LTRIM(RTRIM(p.Nombre)), '')     AS Nombre,
                   CAST(ISNULL(p.Metraje, 0) AS decimal(18,2))                                   AS Area,
                   NULLIF(LTRIM(RTRIM(p.Situacion)), '')                                         AS Situacion,
                   NULLIF(LTRIM(RTRIM(p.EstadoContrato)), '')                                    AS EstadoContrato,
                   NULLIF(LTRIM(RTRIM(p.Activo)), '')                                            AS Activo,
                   p.FechaInicio,
                   p.FechaFin,
                   CAST(ISNULL(p.NumeroMeses, 0) AS int)                                         AS Meses,
                   CAST(ISNULL(p.PagoMensual, 0) AS decimal(18,2))                               AS Mensual,
                   p.Moneda,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.PisoTexto)), ''), NULLIF(LTRIM(RTRIM(pi.Nombre)), '')) AS Piso,
                   pi.Numero                                                                     AS PisoOrden,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.DNI)), ''), NULLIF(LTRIM(RTRIM(i.Dni)), ''))   AS Dni,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.RUC)), ''), NULLIF(LTRIM(RTRIM(i.Ruc)), ''))   AS Ruc,
                   p.InquilinoId,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.RepresentanteLegal)), ''),
                            NULLIF(LTRIM(RTRIM(i.RepresentanteLegal)), ''))                      AS RepresentanteLegal,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.Telefono)), ''), NULLIF(LTRIM(RTRIM(p.Celular)), ''),
                            NULLIF(LTRIM(RTRIM(i.Telefono)), ''))                                AS Telefono,
                   NULLIF(LTRIM(RTRIM({SqlBanderas.AlquilerDe("p", "bf")})), '')                 AS CancelaAlquiler,
                   NULLIF(LTRIM(RTRIM({SqlBanderas.MantenimientoDe("p", "bf")})), '')            AS CancelaMantenimiento
            INTO #c
            FROM dbo.Padron p
            LEFT JOIN dbo.Piso pi ON pi.PisoId = p.PisoId
            LEFT JOIN dbo.Inquilino i ON i.InquilinoId = p.InquilinoId
            {SqlBanderas.Resumen("p", "bf")}
            WHERE p.EmpresaId = @EmpresaId
              AND p.BorradoLogico = 0
              AND ({filtro});

            -- 1. Contratos
            SELECT PadronId, Tienda, Reg, Nombre, Area, Situacion, EstadoContrato, Activo, FechaInicio, FechaFin,
                   Meses, Mensual, Moneda, Piso, PisoOrden, Dni, Ruc, InquilinoId, RepresentanteLegal, Telefono,
                   CancelaAlquiler, CancelaMantenimiento
            FROM #c;

            -- 2. Cuotas de alquiler con lo pagado a cada una
            SELECT c.PadronId,
                   TRY_CAST(m.Mes AS int)                                     AS Mes,
                   m.Anno,
                   {SqlVencimiento.FechaVencimientoCuota("m")}                  AS Vence,
                   m.FInicio,
                   m.FFinal,
                   CAST({SqlMontos.Cuota("m")} AS decimal(18,2))              AS Importe,
                   CAST(ISNULL(pc.Pagado, 0) AS decimal(18,2))                AS Pagado,
                   CAST(CASE WHEN ISNULL(m.Estado, 0) = 1 THEN 1 ELSE 0 END AS bit) AS Cancelada
            FROM #c c
            JOIN dbo.Movimiento m
              ON m.EmpresaId = @EmpresaId AND m.Reg = c.Reg AND LTRIM(RTRIM(m.Codigo)) = c.Tienda
            OUTER APPLY (
                SELECT SUM(x.Monto) AS Pagado FROM dbo.PagoCuota x
                WHERE x.EmpresaId = m.EmpresaId AND x.CuotaId = m.MovimientoId AND x.Anulado = 0
            ) pc
            WHERE m.Op = 'I' AND m.Serie IS NULL AND m.Mes IS NOT NULL AND m.FechaAnu IS NULL
              AND UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))) = 'ALQUILER';

            -- 3. Recibos de alquiler válidos, separados por su moneda
            SELECT c.PadronId,
                   CAST(SUM(CASE WHEN {SqlMontos.EsDolares("r.Moneda")} = 1
                                 THEN COALESCE(NULLIF(r.MontoD, 0), r.MontoS, 0) ELSE 0 END) AS decimal(18,2)) AS EnDolares,
                   CAST(SUM(CASE WHEN {SqlMontos.EsDolares("r.Moneda")} = 0
                                 THEN COALESCE(NULLIF(r.MontoS, 0), r.MontoD, 0) ELSE 0 END) AS decimal(18,2)) AS EnSoles,
                   CAST(SUM(CASE WHEN {SqlMontos.EsDolares("r.Moneda")} = 1
                                 THEN ISNULL(r.Soles, 0) ELSE 0 END) AS decimal(18,2))                       AS DolaresEnSoles
            FROM #c c
            JOIN dbo.Movimiento r
              ON r.EmpresaId = @EmpresaId AND r.Reg = c.Reg AND LTRIM(RTRIM(r.Codigo)) = c.Tienda
            WHERE r.Op = 'I' AND r.Serie IS NOT NULL AND ISNULL(r.Estado, 0) = 1
              AND UPPER(LTRIM(RTRIM(ISNULL(r.Grupo, '')))) = 'ALQUILER'
            GROUP BY c.PadronId;

            -- 4. Cuotas de mantenimiento: importe y lo pagado
            SELECT c.PadronId,
                   CAST(SUM({SqlMontos.Cuota("m")}) AS decimal(18,2)) AS Importe,
                   CAST(SUM(CASE WHEN ISNULL(m.Estado, 0) = 1 THEN {SqlMontos.Cuota("m")}
                                 WHEN ISNULL(pc.Pagado, 0) > {SqlMontos.Cuota("m")} THEN {SqlMontos.Cuota("m")}
                                 ELSE ISNULL(pc.Pagado, 0) END) AS decimal(18,2)) AS Pagado
            FROM #c c
            JOIN dbo.Movimiento m
              ON m.EmpresaId = @EmpresaId AND m.Reg = c.Reg AND LTRIM(RTRIM(m.Codigo)) = c.Tienda
            OUTER APPLY (
                SELECT SUM(x.Monto) AS Pagado FROM dbo.PagoCuota x
                WHERE x.EmpresaId = m.EmpresaId AND x.CuotaId = m.MovimientoId AND x.Anulado = 0
            ) pc
            WHERE m.Op = 'I' AND m.Serie IS NULL AND m.Mes IS NOT NULL AND m.FechaAnu IS NULL
              AND UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))) = 'MANTENIMIENTO'
            GROUP BY c.PadronId;

            -- 5. Cargos de mantenimiento heredados de CtaCte, sin cuota del mismo mes
            SELECT c.PadronId, CAST(SUM(ISNULL(cc.MontoD, 0)) AS decimal(18,2))
            FROM #c c
            JOIN dbo.CtaCte cc
              ON cc.EmpresaId = @EmpresaId AND cc.Reg = c.Reg AND LTRIM(RTRIM(cc.Puesto)) = c.Tienda
            WHERE UPPER(LTRIM(RTRIM(ISNULL(cc.Grupo, '')))) = 'MANTENIMIENTO'
              AND NOT EXISTS (
                    SELECT 1 FROM dbo.Movimiento mc
                    WHERE mc.EmpresaId = cc.EmpresaId
                      AND mc.Reg = cc.Reg
                      AND LTRIM(RTRIM(mc.Codigo)) = LTRIM(RTRIM(cc.Puesto))
                      AND mc.Op = 'I' AND mc.Serie IS NULL AND mc.Mes IS NOT NULL
                      AND UPPER(LTRIM(RTRIM(ISNULL(mc.Grupo, '')))) = 'MANTENIMIENTO'
                      AND mc.Anno = cc.Anno
                      AND TRY_CAST(mc.Mes AS int) = TRY_CAST(cc.Mes AS int))
            GROUP BY c.PadronId;

            -- 6. Cobros de mantenimiento que no quedaron aplicados a ninguna cuota
            SELECT c.PadronId, CAST(SUM(ISNULL(r.MontoS, 0) - ISNULL(a.Asignado, 0)) AS decimal(18,2))
            FROM #c c
            JOIN dbo.Movimiento r
              ON r.EmpresaId = @EmpresaId AND r.Reg = c.Reg AND LTRIM(RTRIM(r.Codigo)) = c.Tienda
            OUTER APPLY (
                SELECT SUM(x.Monto) AS Asignado FROM dbo.PagoCuota x
                WHERE x.EmpresaId = r.EmpresaId AND x.ReciboId = r.MovimientoId AND x.Anulado = 0
            ) a
            WHERE r.Op = 'I' AND r.Serie IS NOT NULL AND ISNULL(r.Estado, 0) = 1
              AND UPPER(LTRIM(RTRIM(ISNULL(r.Grupo, '')))) = 'MANTENIMIENTO'
            GROUP BY c.PadronId;

            -- 7. Último memorándum de alquiler que recibió cada contrato
            SELECT c.PadronId, x.Numero, x.Fecha, x.TotalSoles, x.TotalDolares
            FROM #c c
            CROSS APPLY (
                SELECT TOP 1 e.Numero, e.Fecha, ca.TotalSoles, ca.TotalDolares
                FROM dbo.MemorandumCarta ca
                JOIN dbo.MemorandumEmision e ON e.MemorandumEmisionId = ca.MemorandumEmisionId
                WHERE ca.EmpresaId = @EmpresaId
                  AND UPPER(LTRIM(RTRIM(e.Tipo))) = 'ALQUILER'
                  AND c.Reg IS NOT NULL
                  AND ',' + REPLACE(ISNULL(ca.Regs, ''), ' ', '') + ',' LIKE '%,' + CAST(c.Reg AS varchar(20)) + ',%'
                ORDER BY e.Fecha DESC, e.MemorandumEmisionId DESC
            ) x;

            DROP TABLE #c;
            """;

        var contratos = new List<SituacionActual>();
        var cuotas = new Dictionary<int, List<CuotaSituacion>>();
        var recibos = new Dictionary<int, (decimal EnDolares, decimal EnSoles, decimal DolaresEnSoles)>();
        var mantCuotas = new Dictionary<int, (decimal Importe, decimal Pagado)>();
        var mantHeredado = new Dictionary<int, decimal>();
        var mantLibres = new Dictionary<int, decimal>();
        var memos = new Dictionary<int, (string Numero, DateTime Fecha, decimal Soles, decimal Dolares)>();

        await using (var conn = CreateConnection())
        {
            await conn.OpenAsync(cancellationToken);
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 90 };
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            parametros(cmd.Parameters);

            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                contratos.Add(LeerContrato(r, empresaId));
            }

            await r.NextResultAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                var id = r.GetInt32(0);
                if (!cuotas.TryGetValue(id, out var lista))
                {
                    cuotas[id] = lista = [];
                }

                lista.Add(new CuotaSituacion(
                    Mes: r.IsDBNull(1) ? null : r.GetInt32(1),
                    Anno: r.IsDBNull(2) ? null : r.GetInt32(2),
                    Vence: r.IsDBNull(3) ? null : r.GetDateTime(3),
                    Desde: r.IsDBNull(4) ? null : r.GetDateTime(4),
                    Hasta: r.IsDBNull(5) ? null : r.GetDateTime(5),
                    Importe: r.GetDecimal(6),
                    Pagado: r.GetDecimal(7),
                    Cancelada: r.GetBoolean(8)));
            }

            await r.NextResultAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                recibos[r.GetInt32(0)] = (r.GetDecimal(1), r.GetDecimal(2), r.GetDecimal(3));
            }

            await r.NextResultAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                mantCuotas[r.GetInt32(0)] = (r.GetDecimal(1), r.GetDecimal(2));
            }

            await r.NextResultAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                mantHeredado[r.GetInt32(0)] = r.GetDecimal(1);
            }

            await r.NextResultAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                mantLibres[r.GetInt32(0)] = r.GetDecimal(1);
            }

            await r.NextResultAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                memos[r.GetInt32(0)] = (r.GetString(1), r.GetDateTime(2), r.GetDecimal(3), r.GetDecimal(4));
            }
        }

        var hoy = HoraPeru.Hoy();
        var ahora = HoraPeru.Ahora();
        foreach (var s in contratos)
        {
            var esDolares = Monedas.EsDolares(s.Moneda);
            var (enDolares, enSoles, dolaresEnSoles) = recibos.TryGetValue(s.PadronId, out var rec) ? rec : default;
            // Recibos en la moneda del contrato; uno en dólares de un contrato en soles cuenta por los
            // soles que se entregaron.
            var pagos = esDolares ? enDolares : enSoles + dolaresEnSoles;

            var calculo = SituacionActualCalculo.Calcular(
                new ContratoSituacion(s.FechaInicio, s.FechaFin, s.Meses, s.Mensual),
                cuotas.TryGetValue(s.PadronId, out var lista) ? lista : [],
                pagos,
                hoy);

            s.Moneda = esDolares ? Monedas.Dolares : Monedas.Soles;
            s.Origen = calculo.Origen;
            s.Cuotas = calculo.Cuotas;
            s.CuotasVencidas = calculo.CuotasVencidas;
            s.TotalSoles = esDolares ? 0m : calculo.Total;
            s.TotalDolares = esDolares ? calculo.Total : 0m;
            s.ACuenta = calculo.ACuenta;
            s.SaldoSoles = esDolares ? 0m : calculo.Saldo;
            s.SaldoDolares = esDolares ? calculo.Saldo : 0m;
            s.R1 = calculo.R1;
            s.R2 = calculo.R2;
            s.R3 = calculo.R3;
            s.R3Soles = esDolares ? 0m : calculo.SaldoVencido;
            s.R3Dolares = esDolares ? calculo.SaldoVencido : 0m;
            s.Periodo = calculo.Periodo;
            s.Vencimiento = calculo.Vencimiento;
            s.ProximoVencimiento = calculo.ProximoVencimiento;
            s.Estado = calculo.Estado;
            s.CreatedAt = ahora;

            // Mantenimiento: lo que falta de las cuotas más los cargos heredados que lo cobrado
            // sin aplicar no alcanzó a cubrir. Es la misma deuda que usa Cobranza.
            var (importeMant, pagadoMant) = mantCuotas.TryGetValue(s.PadronId, out var mc) ? mc : default;
            var heredado = mantHeredado.TryGetValue(s.PadronId, out var h) ? h : 0m;
            var libres = mantLibres.TryGetValue(s.PadronId, out var l) ? l : 0m;
            var saldoMant = Math.Max(0m, importeMant - pagadoMant) + Math.Max(0m, heredado - Math.Max(0m, libres));
            s.TotalMantenimiento = importeMant + heredado;
            s.SaldoMantenimiento = saldoMant;
            s.ACuentaMantenimiento = s.TotalMantenimiento - saldoMant;

            if (memos.TryGetValue(s.PadronId, out var memo))
            {
                s.MemoNumero = memo.Numero;
                s.MemoFecha = memo.Fecha;
                s.MemoSoles = memo.Soles;
                s.MemoDolares = memo.Dolares;
            }
        }

        return contratos
            .OrderBy(s => s.PisoOrden ?? int.MaxValue)
            .ThenBy(s => s.Tienda, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.Reg)
            .ToList();
    }

    private static SituacionActual LeerContrato(SqlDataReader r, int empresaId) => new()
    {
        SituacionActualId = r.GetInt32(0),
        PadronId = r.GetInt32(0),
        EmpresaId = empresaId,
        Tienda = r.GetString(1),
        Reg = r.IsDBNull(2) ? 0 : r.GetInt32(2),
        Nombre = r.GetString(3),
        Area = r.GetDecimal(4),
        Situacion = r.IsDBNull(5) ? null : r.GetString(5),
        EstadoContrato = r.IsDBNull(6) ? null : r.GetString(6),
        Activo = r.IsDBNull(7) ? null : r.GetString(7),
        FechaInicio = r.IsDBNull(8) ? null : r.GetDateTime(8),
        FechaFin = r.IsDBNull(9) ? null : r.GetDateTime(9),
        Meses = r.GetInt32(10),
        Mensual = r.GetDecimal(11),
        Moneda = r.IsDBNull(12) ? null : r.GetString(12),
        Piso = r.IsDBNull(13) ? null : r.GetString(13),
        PisoOrden = r.IsDBNull(14) ? null : r.GetInt32(14),
        Dni = r.IsDBNull(15) ? null : r.GetString(15),
        Ruc = r.IsDBNull(16) ? null : r.GetString(16),
        InquilinoId = r.IsDBNull(17) ? null : r.GetInt32(17),
        RepresentanteLegal = r.IsDBNull(18) ? null : r.GetString(18),
        Telefono = r.IsDBNull(19) ? null : r.GetString(19),
        CancelaAlquiler = r.IsDBNull(20) ? null : r.GetString(20),
        CancelaMantenimiento = r.IsDBNull(21) ? null : r.GetString(21),
    };
}
