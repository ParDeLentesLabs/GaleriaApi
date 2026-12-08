using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class GastoMantenimientoRepository : BaseRepository, IGastoMantenimientoRepository
{
    public GastoMantenimientoRepository(IConfiguration configuration) : base(configuration) { }

    public async Task<IReadOnlyList<GastoMantenimientoItem>> ObtenerPadronAsync(
        int empresaId, int? mes, int? anno, string? cconcepto, CancellationToken ct = default)
    {
        // El nombre util en la grilla es el del cliente que ocupa la tienda: Padron.Nombre
        // suele traer el nombre del local ("LOCAL 101") y no dice a quien se le cobra. Se
        // prioriza el del inquilino, igual que en el recibo de cobranza.
        //
        // Cuando llegan mes/anno/concepto se adjunta el estado del cargo de ese mes, para que
        // la pantalla distinga la tienda que falta facturar de la que ya esta generada (y se
        // omitiria en silencio al volver a generar) y de la que ya se cobro. Un cargo con un
        // codigo equivalente (VA002 para E006) tambien cuenta como generado.
        var equivalentes = ConceptosEquivalentes.Con(cconcepto).Skip(1).ToList();
        var listaConceptos = string.Join(", ",
            new[] { "@CConcepto" }.Concat(equivalentes.Select((_, i) => $"@CEq{i}")));

        var sql = $"""
            DECLARE @Consultar bit = CASE WHEN @Mes IS NULL OR @Anno IS NULL OR @CConcepto IS NULL
                                          THEN 0 ELSE 1 END;

            SELECT
                p.Puesto,
                COALESCE(p.PisoTexto, pi.Nombre, '') AS PisoNombre,
                ISNULL(NULLIF(LTRIM(RTRIM(i.Nombre)), ''), ISNULL(p.Nombre, '')) AS Nombre,
                ISNULL(p.Nombre, '')  AS Local,
                CASE WHEN NULLIF(LTRIM(RTRIM(i.Nombre)), '') IS NULL THEN 0 ELSE 1 END AS TieneCliente,
                -- Sin inquilino el padron a veces guarda el nombre de la persona y a veces
                -- solo la etiqueta del local. Solo el segundo caso deja la fila sin saber
                -- a quien se le cobra, y es el que la grilla marca.
                CASE WHEN NULLIF(LTRIM(RTRIM(i.Nombre)), '') IS NULL
                      AND (NULLIF(LTRIM(RTRIM(ISNULL(p.Nombre, ''))), '') IS NULL
                           OR UPPER(LTRIM(RTRIM(p.Nombre))) = 'LIBRE'
                           OR UPPER(LTRIM(RTRIM(p.Nombre))) = UPPER(LTRIM(RTRIM(p.Puesto)))
                           OR UPPER(LTRIM(RTRIM(p.Nombre))) = 'LOCAL ' + UPPER(LTRIM(RTRIM(p.Puesto))))
                     THEN 1 ELSE 0 END AS SinCliente,
                ISNULL(p.Metraje, 0)  AS Metraje,
                ISNULL(p.Varios, 0)   AS Varios,
                ISNULL(p.Situacion,'') AS Situacion,
                ISNULL(p.Reg, 0)      AS Reg,
                ISNULL(p.Libre, '')   AS Libre,
                ISNULL(cc.MontoD, 0)  AS MontoMes,
                CASE WHEN cc.Recibo IS NULL THEN 0 ELSE 1 END AS YaGenerada,
                ISNULL(cc.Recibo, '') AS ReciboMes,
                ISNULL(mv.Pagado, 0)  AS PagadoMes,
                ISNULL(mv.Estado, 0)  AS CobradaMes
            FROM dbo.PadronActivo p WITH (NOLOCK)
            LEFT JOIN dbo.Piso pi WITH (NOLOCK) ON pi.PisoId = p.PisoId
            LEFT JOIN dbo.Inquilino i WITH (NOLOCK) ON i.InquilinoId = p.InquilinoId
            OUTER APPLY (
                SELECT TOP 1 c.MontoD, c.Recibo, c.Concepto
                FROM dbo.CtaCte c WITH (NOLOCK)
                WHERE @Consultar = 1
                  AND c.EmpresaId = p.EmpresaId
                  AND LTRIM(RTRIM(c.Puesto))    = LTRIM(RTRIM(p.Puesto))
                  AND LTRIM(RTRIM(c.Mes))       = @Mes
                  AND c.Anno                    = @Anno
                  AND LTRIM(RTRIM(c.CConcepto)) IN ({listaConceptos})
                  AND UPPER(LTRIM(RTRIM(ISNULL(c.Concepto,'')))) <> 'ANULADO'
                ORDER BY c.CtaCteId DESC
            ) cc
            OUTER APPLY (
                SELECT TOP 1
                    CAST(ISNULL(m.Estado, 0) AS int) AS Estado,
                    ISNULL((SELECT SUM(pc.Monto) FROM dbo.PagoCuota pc WITH (NOLOCK)
                            WHERE pc.EmpresaId = m.EmpresaId
                              AND pc.CuotaId   = m.MovimientoId
                              AND pc.Anulado   = 0), 0) AS Pagado
                FROM dbo.Movimiento m WITH (NOLOCK)
                WHERE @Consultar = 1
                  AND cc.Recibo IS NOT NULL
                  AND m.EmpresaId = p.EmpresaId
                  AND LTRIM(RTRIM(ISNULL(m.Codigo,''))) = LTRIM(RTRIM(p.Puesto))
                  AND m.Grupo = 'MANTENIMIENTO'
                  AND m.Op    = 'I'
                  AND m.Serie IS NULL
                  -- Movimiento no guarda el codigo de concepto, solo su texto: sin este
                  -- filtro la cuota de luz o de agua del mismo mes se tomaba como si
                  -- fuera la del concepto consultado.
                  AND UPPER(LTRIM(RTRIM(ISNULL(m.Concepto,'')))) = UPPER(LTRIM(RTRIM(cc.Concepto)))
                  AND LTRIM(RTRIM(ISNULL(m.Mes,''))) = @Mes
                  AND m.Anno = @Anno
                ORDER BY m.MovimientoId DESC
            ) mv
            WHERE p.EmpresaId = @EmpresaId
              AND ISNULL(p.Activo,'') <> 'N'
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion,'')))) = 'ACTUAL'
            ORDER BY p.Puesto;
            """;

        var items = new List<GastoMantenimientoItem>();
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Mes",  mes.HasValue  ? (object)mes.Value.ToString() : DBNull.Value);
        cmd.Parameters.AddWithValue("@Anno", anno.HasValue ? (object)anno.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@CConcepto", string.IsNullOrWhiteSpace(cconcepto)
                                                  ? DBNull.Value : (object)cconcepto.Trim());
        for (var i = 0; i < equivalentes.Count; i++)
            cmd.Parameters.AddWithValue($"@CEq{i}", equivalentes[i]);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(new GastoMantenimientoItem
            {
                Puesto       = reader.GetString(0),
                PisoNombre   = reader.GetString(1),
                Nombre       = reader.GetString(2),
                Local        = reader.GetString(3),
                TieneCliente = reader.GetInt32(4) == 1,
                SinCliente   = reader.GetInt32(5) == 1,
                Metraje      = reader.GetDecimal(6),
                Varios       = reader.GetDecimal(7),
                Situacion    = reader.GetString(8),
                Reg          = reader.GetInt32(9),
                Libre        = reader.GetString(10),
                MontoMes     = reader.GetDecimal(11),
                YaGenerada   = reader.GetInt32(12) == 1,
                ReciboMes    = reader.GetString(13),
                PagadoMes    = reader.GetDecimal(14),
                CobradaMes   = reader.GetInt32(15) == 1,
            });
        }
        return items;
    }

    public async Task<IReadOnlyList<ConceptoMantenimiento>> ObtenerConceptosAsync(
        int empresaId, CancellationToken ct = default)
    {
        // Solo conceptos de cobro (Tc E), como gman.scx (PLAN_5 con TC="E" y grupo MANTENIMIENTO):
        // antes salian tambien los egresos (VA002, PARINACOCHAS, TACNA) y la pantalla podia
        // generar el mantenimiento un mes con un codigo y al siguiente con otro. Los arbitrios no
        // se cargan al inquilino: los paga la administracion (regla del 14/09).
        const string sql = """
            SELECT
                LTRIM(RTRIM(Codigo)) AS CConcepto,
                LTRIM(RTRIM(COALESCE(NULLIF(Cuenta,''), Codigo))) AS Concepto
            FROM dbo.ConceptoEgreso WITH (NOLOCK)
            WHERE EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(Grupo))) = 'MANTENIMIENTO'
              AND UPPER(LTRIM(RTRIM(ISNULL(Tc, '')))) = 'E'
              AND UPPER(LTRIM(RTRIM(Codigo))) NOT IN ('E003', 'AR')
              AND Activo = 1
              AND Codigo IS NOT NULL AND Codigo <> ''
            ORDER BY Concepto;
            """;

        var items = new List<ConceptoMantenimiento>();
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(new ConceptoMantenimiento
            {
                CConcepto = reader.GetString(0),
                Concepto  = reader.GetString(1),
            });
        }
        return items;
    }

    public async Task<int> ObtenerProximoReciboAsync(int empresaId, CancellationToken ct = default)
    {
        // NOLOCK avoids blocking concurrent reads on the large CtaCte table.
        // Short timeout: frontend already defaults to 1 if this is slow.
        const string sql = """
            SELECT ISNULL(MAX(TRY_CAST(Recibo AS INT)), 0) + 1
            FROM dbo.CtaCte WITH (NOLOCK)
            WHERE EmpresaId = @EmpresaId
              AND ISNUMERIC(Recibo) = 1;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 10 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result);
    }

    public async Task<IReadOnlyDictionary<string, decimal>> ObtenerMontosMesAnteriorAsync(
        int empresaId, int mes, int anno, string cconcepto, CancellationToken ct = default)
    {
        // El mes anterior generado con un codigo equivalente (VA002 para E006) tambien se copia.
        var conceptos = ConceptosEquivalentes.Con(cconcepto);
        var lista = string.Join(", ", conceptos.Select((_, i) => $"@CConcepto{i}"));
        var sql = $"""
            SELECT LTRIM(RTRIM(Puesto)), ISNULL(MontoD, 0)
            FROM dbo.CtaCte WITH (NOLOCK)
            WHERE EmpresaId  = @EmpresaId
              AND LTRIM(RTRIM(Mes))      = @Mes
              AND Anno                   = @Anno
              AND UPPER(LTRIM(RTRIM(CConcepto))) IN ({lista})
              AND UPPER(LTRIM(RTRIM(ISNULL(Concepto,'')))) <> 'ANULADO'
            ORDER BY CtaCteId;
            """;

        var dict = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Mes",       mes.ToString());
        cmd.Parameters.AddWithValue("@Anno",      anno);
        for (var i = 0; i < conceptos.Count; i++)
            cmd.Parameters.AddWithValue($"@CConcepto{i}", conceptos[i]);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var puesto = reader.GetString(0);
            var monto  = reader.GetDecimal(1);
            dict[puesto] = monto;
        }
        return dict;
    }

    public async Task<GenerarGastoMantenimientoResultado> GenerarDeudaAsync(
        int empresaId, GenerarGastoMantenimientoRequest req, CancellationToken ct = default)
    {
        var resultado = new GenerarGastoMantenimientoResultado();

        // El concepto y sus equivalentes: la energía que generaba antes la web con LUZ es la
        // misma deuda que la de E004.
        var conceptos = new[] { req.CConcepto }
            .Concat(req.ConceptosEquivalentes ?? [])
            .Select(c => c?.Trim() ?? string.Empty)
            .Where(c => c.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var listaConceptos = string.Join(", ", conceptos.Select((_, i) => $"@CConcepto{i}"));

        var checkSql = $"""
            SELECT COUNT(1) FROM dbo.CtaCte
            WHERE EmpresaId  = @EmpresaId
              AND LTRIM(RTRIM(Puesto))   = @Puesto
              AND LTRIM(RTRIM(Mes))      = @Mes
              AND Anno                   = @Anno
              AND LTRIM(RTRIM(CConcepto)) IN ({listaConceptos})
              AND UPPER(LTRIM(RTRIM(ISNULL(Concepto,'')))) <> 'ANULADO';
            """;

        const string insertSql = """
            INSERT INTO dbo.CtaCte
                (EmpresaId, Puesto, Fecha, Recibo, Concepto, CConcepto,
                 Mes, Anno, Moneda, MontoD, FechaVen, Grupo,
                 Reg, Piso, Hasta, Obs, Estado, FechaCreacion)
            VALUES
                (@EmpresaId, @Puesto, @Fecha, @Recibo, @Concepto, @CConcepto,
                 @Mes, @Anno, 'MN', @MontoD, @FechaVen, 'MANTENIMIENTO',
                 @Reg, @Piso, @Hasta, @Obs, 0, GETDATE());
            """;

        // Registers the charge as a pending debt in Movimiento so Cobranza can read and settle it.
        const string insertMovSql = """
            INSERT INTO dbo.Movimiento
                (EmpresaId, Op, Concepto, Codigo, Reg, Piso,
                 Fecha, FechaVen1, FInicio, FFinal,
                 MontoS, MontoD, Moneda, Grupo,
                 Mes, Anno, Estado, FechaCreacion)
            VALUES
                (@EmpresaId, 'I', @Concepto, @Puesto, @Reg, @Piso,
                 @Fecha, @FechaVen, @Fecha, @Hasta,
                 @MontoD, NULL, 'SOLES', 'MANTENIMIENTO',
                 @Mes, @Anno, 0, GETDATE());
            """;

        const string updateSaldoSql = """
            UPDATE dbo.SituacionActual
            SET SaldoSoles = ISNULL(SaldoSoles, 0) + @Monto
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(Tienda)) = @Puesto
              AND Reg = @Reg;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var transaction = conn.BeginTransaction();

        int inserted = 0;
        int numeroActual = req.NumeroInicial;

        try
        {
            // Dos generaciones del mismo concepto y mes a la vez pasaban las dos el control de
            // duplicados antes de insertar.
            await TomarCandadoAsync(conn, transaction,
                $"deuda:{empresaId}:{req.CConcepto.Trim()}:{req.Anno}:{req.Mes}", ct);

            if (numeroActual <= 0)
            {
                await TomarCandadoAsync(conn, transaction, $"recibos:{empresaId}", ct);
                numeroActual = await SiguienteReciboAsync(conn, transaction, empresaId, ct);
            }

            foreach (var linea in req.Lineas)
            {
                // Verificar duplicado
                await using var checkCmd = new SqlCommand(checkSql, conn, transaction);
                checkCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                checkCmd.Parameters.AddWithValue("@Puesto",    linea.Puesto);
                checkCmd.Parameters.AddWithValue("@Mes",       req.Mes);
                checkCmd.Parameters.AddWithValue("@Anno",      req.Anno);
                for (var i = 0; i < conceptos.Count; i++)
                    checkCmd.Parameters.AddWithValue($"@CConcepto{i}", conceptos[i]);
                var count = Convert.ToInt32(await checkCmd.ExecuteScalarAsync(ct));
                if (count > 0)
                {
                    resultado.Detalle.Add(new GenerarGastoMantenimientoLineaResultado
                    {
                        Puesto = linea.Puesto,
                        Monto  = linea.Monto,
                        Estado = "DUPLICADA",
                    });
                    resultado.Omitidas++;
                    continue;
                }

                // Insertar en CtaCte
                var recibo = numeroActual.ToString().PadLeft(8, '0');
                await using var insertCmd = new SqlCommand(insertSql, conn, transaction);
                insertCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                insertCmd.Parameters.AddWithValue("@Puesto",    linea.Puesto);
                insertCmd.Parameters.AddWithValue("@Fecha",     req.FechaEmision.Date);
                insertCmd.Parameters.AddWithValue("@Recibo",    recibo);
                insertCmd.Parameters.AddWithValue("@Concepto",  req.Concepto);
                insertCmd.Parameters.AddWithValue("@CConcepto", req.CConcepto);
                insertCmd.Parameters.AddWithValue("@Mes",       req.Mes);
                insertCmd.Parameters.AddWithValue("@Anno",      req.Anno);
                insertCmd.Parameters.AddWithValue("@MontoD",    linea.Monto);
                insertCmd.Parameters.AddWithValue("@FechaVen",  req.FechaVencimiento.Date);
                insertCmd.Parameters.AddWithValue("@Reg",       linea.Reg);
                insertCmd.Parameters.AddWithValue("@Piso",      RecortarPiso(linea.Piso, 20));
                insertCmd.Parameters.AddWithValue("@Hasta",     (object?)req.LecturaHasta?.Date ?? DBNull.Value);
                insertCmd.Parameters.AddWithValue("@Obs",       string.IsNullOrWhiteSpace(req.Obs) ? DBNull.Value : req.Obs.Trim());
                await insertCmd.ExecuteNonQueryAsync(ct);

                // Registrar en Movimiento como deuda pendiente (Estado=0) para que Cobranza la detecte
                await using var movCmd = new SqlCommand(insertMovSql, conn, transaction);
                movCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                movCmd.Parameters.AddWithValue("@Concepto",  req.Concepto);
                movCmd.Parameters.AddWithValue("@Puesto",    linea.Puesto);
                movCmd.Parameters.AddWithValue("@Reg",       linea.Reg > 0 ? (object)linea.Reg : DBNull.Value);
                movCmd.Parameters.AddWithValue("@Piso",      RecortarPiso(linea.Piso, 10));
                movCmd.Parameters.AddWithValue("@Fecha",     req.FechaEmision.Date);
                movCmd.Parameters.AddWithValue("@FechaVen",  req.FechaVencimiento.Date);
                movCmd.Parameters.AddWithValue("@Hasta",     (object?)req.LecturaHasta?.Date ?? DBNull.Value);
                movCmd.Parameters.AddWithValue("@MontoD",    linea.Monto);
                movCmd.Parameters.AddWithValue("@Mes",       req.Mes.ToString());
                movCmd.Parameters.AddWithValue("@Anno",      req.Anno);
                await movCmd.ExecuteNonQueryAsync(ct);

                // Reflejar la deuda generada en el saldo pendiente de SituacionActual
                await using var saldoCmd = new SqlCommand(updateSaldoSql, conn, transaction);
                saldoCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                saldoCmd.Parameters.AddWithValue("@Puesto",    linea.Puesto);
                saldoCmd.Parameters.AddWithValue("@Reg",       linea.Reg);
                saldoCmd.Parameters.AddWithValue("@Monto",     linea.Monto);
                await saldoCmd.ExecuteNonQueryAsync(ct);

                resultado.Detalle.Add(new GenerarGastoMantenimientoLineaResultado
                {
                    Puesto = linea.Puesto,
                    Monto  = linea.Monto,
                    Estado = "GENERADA",
                    Recibo = recibo,
                });

                inserted++;
                numeroActual++;
            }

            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }

        resultado.Insertadas = inserted;
        return resultado;
    }

    private static async Task TomarCandadoAsync(
        SqlConnection conn, SqlTransaction tx, string recurso, CancellationToken ct)
    {
        const string sql = """
            DECLARE @Resultado int;
            EXEC @Resultado = sp_getapplock @Resource = @Recurso, @LockMode = 'Exclusive',
                                            @LockOwner = 'Transaction', @LockTimeout = 20000;
            SELECT @Resultado;
            """;

        await using var cmd = new SqlCommand(sql, conn, tx) { CommandTimeout = 30 };
        cmd.Parameters.AddWithValue("@Recurso", recurso);
        if (Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) < 0)
            throw new InvalidOperationException(
                "Otra persona está generando esta deuda en este momento. Inténtelo de nuevo en unos segundos.");
    }

    /// <summary>Siguiente recibo, leído dentro de la transacción y con el candado de recibos tomado.</summary>
    private static async Task<int> SiguienteReciboAsync(
        SqlConnection conn, SqlTransaction tx, int empresaId, CancellationToken ct)
    {
        const string sql = """
            SELECT ISNULL(MAX(TRY_CAST(Recibo AS INT)), 0) + 1
            FROM dbo.CtaCte
            WHERE EmpresaId = @EmpresaId
              AND ISNUMERIC(Recibo) = 1;
            """;

        await using var cmd = new SqlCommand(sql, conn, tx) { CommandTimeout = 30 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    /// <summary>
    /// El piso del padrón puede ser más largo que la columna: CtaCte.Piso es nvarchar(20) y
    /// Movimiento.Piso nvarchar(10). Sin recortar, una sola tienda con un piso largo hacía
    /// fallar la generación de todas.
    /// </summary>
    private static object RecortarPiso(string? piso, int largo)
    {
        if (string.IsNullOrWhiteSpace(piso)) return DBNull.Value;
        var limpio = piso.Trim();
        return limpio.Length <= largo ? limpio : limpio[..largo];
    }

    public async Task<IReadOnlyList<PadronLuzItem>> ObtenerPadronConLecturasAsync(
        int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT
                p.Puesto,
                COALESCE(p.PisoTexto, pi.Nombre, '') AS PisoNombre,
                p.Nombre,
                ISNULL(p.Reg, 0) AS Reg,
                ISNULL(p.Situacion, '') AS Situacion,
                ISNULL(p.LecturaAnterior, 0) AS LecturaAnterior,
                ISNULL(p.LecturaActual, 0)   AS LecturaActual,
                ISNULL(p.Consumo, 0)         AS Consumo,
                ISNULL(p.Luz, 0)             AS Luz,
                ISNULL(p.MarcaLuz, '')       AS MarcaLuz
            FROM dbo.PadronActivo p
            LEFT JOIN dbo.Piso pi ON pi.PisoId = p.PisoId
            WHERE p.EmpresaId = @EmpresaId
              AND ISNULL(p.Activo, '') <> 'N'
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) = 'ACTUAL'
            ORDER BY p.Puesto;
            """;

        var items = new List<PadronLuzItem>();
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(new PadronLuzItem
            {
                Puesto          = reader.GetString(0),
                PisoNombre      = reader.GetString(1),
                Nombre          = reader.GetString(2),
                Reg             = reader.GetInt32(3),
                Situacion       = reader.GetString(4),
                LecturaAnterior = reader.GetDecimal(5),
                LecturaActual   = reader.GetDecimal(6),
                Consumo         = reader.GetDecimal(7),
                Luz             = reader.GetDecimal(8),
                MarcaLuz        = reader.GetString(9),
            });
        }
        return items;
    }

    /// <summary>
    /// Filas del padrón de la tienda que reciben la lectura del medidor (luz o agua): las que no están VENCIDO. Antes se
    /// grababa también en los contratos vencidos de la tienda (B-18 del CODIGO 123). Si la tienda solo tiene contratos
    /// vencidos, se graba en ellos, como antes.
    /// </summary>
    private const string FilasQueLeenElMedidor = """
        PadronId IN (
                SELECT f.PadronId FROM dbo.Padron f
                WHERE f.EmpresaId = @EmpresaId
                  AND LTRIM(RTRIM(f.Puesto)) = LTRIM(RTRIM(@Puesto))
                  AND ISNULL(f.BorradoLogico, 0) = 0
                  AND (UPPER(LTRIM(RTRIM(ISNULL(f.Situacion, '')))) <> 'VENCIDO'
                       OR NOT EXISTS (SELECT 1 FROM dbo.Padron v
                                      WHERE v.EmpresaId = @EmpresaId
                                        AND LTRIM(RTRIM(v.Puesto)) = LTRIM(RTRIM(@Puesto))
                                        AND ISNULL(v.BorradoLogico, 0) = 0
                                        AND UPPER(LTRIM(RTRIM(ISNULL(v.Situacion, '')))) <> 'VENCIDO')))
        """;

    public async Task<int> ActualizarLecturasAsync(
        int empresaId, decimal factor, int anno, int mes,
        IEnumerable<(string Puesto, decimal LecturaActual)> lineas,
        CancellationToken ct = default)
    {
        // FoxPro workflow: shift L.Actual → L.Anterior, then store new reading as L.Actual.
        // El ISNULL va tambien en la comparacion: un medidor que nunca se leyo tiene
        // LecturaActual NULL, y "@LecturaActual >= NULL" no es verdadero, asi que la
        // primera lectura caia en el ELSE y se facturaba 0. Agua ya lo hacia bien.
        const string sqlUpdate = $"""
            UPDATE dbo.Padron SET
                LecturaAnterior = LecturaActual,
                LecturaActual   = @LecturaActual,
                Consumo         = CASE WHEN @LecturaActual >= ISNULL(LecturaActual, 0)
                                       THEN @LecturaActual - ISNULL(LecturaActual, 0)
                                       ELSE 0 END,
                Luz             = CASE WHEN @LecturaActual >= ISNULL(LecturaActual, 0)
                                       THEN (@LecturaActual - ISNULL(LecturaActual, 0)) * @Factor
                                       ELSE 0 END,
                FechaModificacion = GETDATE()
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(Puesto)) = LTRIM(RTRIM(@Puesto))
              AND {FilasQueLeenElMedidor};
            """;

        const string sqlMerge = $"""
            MERGE dbo.PadronLectura AS tgt
            USING (
                SELECT p.PadronId,
                       p.LecturaAnterior,
                       p.LecturaActual,
                       p.Consumo,
                       p.Luz,
                       ISNULL(p.MarcaLuz, '') AS MarcaLuz
                FROM dbo.Padron p
                WHERE p.EmpresaId = @EmpresaId
                  AND LTRIM(RTRIM(p.Puesto)) = LTRIM(RTRIM(@Puesto))
                  AND {FilasQueLeenElMedidor}
            ) AS src ON tgt.PadronId = src.PadronId
                     AND tgt.Anno = @Anno
                     AND tgt.Mes  = @Mes
            WHEN MATCHED THEN
                UPDATE SET
                    tgt.LecturaAnterior   = src.LecturaAnterior,
                    tgt.LecturaActual     = src.LecturaActual,
                    tgt.Consumo           = src.Consumo,
                    tgt.Luz               = src.Luz,
                    tgt.MarcaLuz          = src.MarcaLuz,
                    tgt.FechaModificacion = GETDATE()
            WHEN NOT MATCHED BY TARGET THEN
                INSERT (PadronId, Anno, Mes,
                        LecturaAnterior, LecturaActual, Consumo, Luz, MarcaLuz,
                        FechaCreacion, FechaModificacion)
                VALUES (src.PadronId, @Anno, @Mes,
                        src.LecturaAnterior, src.LecturaActual, src.Consumo, src.Luz, src.MarcaLuz,
                        GETDATE(), GETDATE());
            """;

        var mesStr = mes.ToString();

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var tx = conn.BeginTransaction();
        var actualizadas = 0;
        try
        {
            foreach (var (puesto, lActual) in lineas)
            {
                await using var cmd = new SqlCommand(sqlUpdate, conn, tx);
                cmd.Parameters.AddWithValue("@LecturaActual", lActual);
                cmd.Parameters.AddWithValue("@Factor",        factor);
                cmd.Parameters.AddWithValue("@EmpresaId",     empresaId);
                cmd.Parameters.AddWithValue("@Puesto",        puesto);
                // Se cuenta lo que realmente se actualizo: un puesto que no existe no
                // toca ninguna fila y el usuario tiene que enterarse.
                actualizadas += await cmd.ExecuteNonQueryAsync(ct);

                await using var merge = new SqlCommand(sqlMerge, conn, tx);
                merge.Parameters.AddWithValue("@EmpresaId", empresaId);
                merge.Parameters.AddWithValue("@Puesto",    puesto);
                merge.Parameters.AddWithValue("@Anno",      anno);
                merge.Parameters.AddWithValue("@Mes",       mesStr);
                await merge.ExecuteNonQueryAsync(ct);
            }
            await tx.CommitAsync(ct);
            return actualizadas;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<IReadOnlyList<PadronAguaItem>> ObtenerPadronConLecturasAguaAsync(
        int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT
                p.Puesto,
                COALESCE(p.PisoTexto, pi.Nombre, '') AS PisoNombre,
                p.Nombre,
                ISNULL(p.Reg, 0) AS Reg,
                ISNULL(p.Situacion, '') AS Situacion,
                ISNULL(p.LecturaAnterior1, 0) AS LecturaAguaAnterior,
                ISNULL(p.LecturaActual1, 0)   AS LecturaAguaActual,
                ISNULL(p.ConsumoAgua, 0)          AS ConsumoAgua,
                ISNULL(p.Agua, 0)                 AS Agua,
                ISNULL(p.MarcaAgua, '')            AS MarcaAgua
            FROM dbo.PadronActivo p
            LEFT JOIN dbo.Piso pi ON pi.PisoId = p.PisoId
            WHERE p.EmpresaId = @EmpresaId
              AND ISNULL(p.Activo, '') <> 'N'
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) = 'ACTUAL'
            ORDER BY p.Puesto;
            """;

        var items = new List<PadronAguaItem>();
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(new PadronAguaItem
            {
                Puesto               = reader.GetString(0),
                PisoNombre           = reader.GetString(1),
                Nombre               = reader.GetString(2),
                Reg                  = reader.GetInt32(3),
                Situacion            = reader.GetString(4),
                LecturaAguaAnterior  = reader.GetDecimal(5),
                LecturaAguaActual    = reader.GetDecimal(6),
                ConsumoAgua          = reader.GetDecimal(7),
                Agua                 = reader.GetDecimal(8),
                MarcaAgua            = reader.GetString(9),
            });
        }
        return items;
    }

    public async Task<int> ActualizarLecturasAguaAsync(
        int empresaId, decimal factor, int anno, int mes,
        IEnumerable<(string Puesto, decimal LecturaActual)> lineas,
        string usuario,
        CancellationToken ct = default)
    {
        const string sqlUpdate = $"""
            UPDATE dbo.Padron SET
                LecturaAnterior1 = LecturaActual1,
                LecturaActual1   = @LecturaActual,
                ConsumoAgua      = CASE WHEN @LecturaActual >= ISNULL(LecturaActual1, 0)
                                        THEN @LecturaActual - ISNULL(LecturaActual1, 0)
                                        ELSE 0 END,
                Agua             = CASE WHEN @LecturaActual >= ISNULL(LecturaActual1, 0)
                                        THEN (@LecturaActual - ISNULL(LecturaActual1, 0)) * @Factor
                                        ELSE 0 END,
                FechaModificacion = GETDATE()
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(Puesto)) = LTRIM(RTRIM(@Puesto))
              AND {FilasQueLeenElMedidor};
            """;

        const string sqlMerge = $"""
            MERGE dbo.PadronLectura AS tgt
            USING (
                SELECT p.PadronId,
                       p.LecturaAnterior1,
                       p.LecturaActual1,
                       p.ConsumoAgua,
                       p.Agua,
                       ISNULL(p.MarcaAgua, '') AS MarcaAgua
                FROM dbo.Padron p
                WHERE p.EmpresaId = @EmpresaId
                  AND LTRIM(RTRIM(p.Puesto)) = LTRIM(RTRIM(@Puesto))
                  AND {FilasQueLeenElMedidor}
            ) AS src ON tgt.PadronId = src.PadronId
                     AND tgt.Anno = @Anno
                     AND tgt.Mes  = @Mes
            WHEN MATCHED THEN
                UPDATE SET
                    tgt.LecturaAnteriorAgua = src.LecturaAnterior1,
                    tgt.LecturaActualAgua   = src.LecturaActual1,
                    tgt.ConsumoAgua         = src.ConsumoAgua,
                    tgt.Agua                = src.Agua,
                    tgt.MarcaAgua           = src.MarcaAgua,
                    tgt.FechaModificacion   = GETDATE()
            WHEN NOT MATCHED BY TARGET THEN
                INSERT (PadronId, Anno, Mes,
                        LecturaAnteriorAgua, LecturaActualAgua, ConsumoAgua, Agua, MarcaAgua,
                        FechaCreacion, FechaModificacion)
                VALUES (src.PadronId, @Anno, @Mes,
                        src.LecturaAnterior1, src.LecturaActual1, src.ConsumoAgua, src.Agua, src.MarcaAgua,
                        GETDATE(), GETDATE());
            """;

        var mesStr = mes.ToString();

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await EsquemaFase2.AsegurarAsync(conn, ct);
        await using var tx = conn.BeginTransaction();
        var actualizadas = 0;
        try
        {
            foreach (var (puesto, lActual) in lineas)
            {
                await using var cmd = new SqlCommand(sqlUpdate, conn, tx);
                cmd.Parameters.AddWithValue("@LecturaActual", lActual);
                cmd.Parameters.AddWithValue("@Factor",        factor);
                cmd.Parameters.AddWithValue("@EmpresaId",     empresaId);
                cmd.Parameters.AddWithValue("@Puesto",        puesto);
                // Se cuenta lo que realmente se actualizo: un puesto que no existe no
                // toca ninguna fila y el usuario tiene que enterarse.
                actualizadas += await cmd.ExecuteNonQueryAsync(ct);

                await using var merge = new SqlCommand(sqlMerge, conn, tx);
                merge.Parameters.AddWithValue("@EmpresaId", empresaId);
                merge.Parameters.AddWithValue("@Puesto",    puesto);
                merge.Parameters.AddWithValue("@Anno",      anno);
                merge.Parameters.AddWithValue("@Mes",       mesStr);
                await merge.ExecuteNonQueryAsync(ct);
            }

            // El factor con que se cobró queda en el histórico si cambió: es el que la pantalla trae la
            // próxima vez (antes arrancaba en 1.00 y nadie se enteraba, B-51).
            if (actualizadas > 0)
                await AnotarFactorAsync(conn, tx, empresaId, ReglasFactorServicio.Agua, factor, usuario, ct);

            await tx.CommitAsync(ct);
            return actualizadas;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    /// <summary>
    /// Anota el factor si no es el último del servicio. El último se lee con UPDLOCK/HOLDLOCK: dos guardados a la
    /// vez con el mismo factor nuevo no dejan dos filas iguales.
    /// </summary>
    private static async Task AnotarFactorAsync(
        SqlConnection conn, SqlTransaction tx, int empresaId, string servicio, decimal factor, string usuario,
        CancellationToken ct)
    {
        const string sqlUltimo = """
            SELECT TOP 1 Factor
            FROM dbo.FactorServicio WITH (UPDLOCK, HOLDLOCK)
            WHERE EmpresaId = @EmpresaId AND Servicio = @Servicio
            ORDER BY FactorServicioId DESC;
            """;
        await using var leer = new SqlCommand(sqlUltimo, conn, tx);
        leer.Parameters.AddWithValue("@EmpresaId", empresaId);
        leer.Parameters.AddWithValue("@Servicio",  servicio);
        var ultimo = await leer.ExecuteScalarAsync(ct) is decimal d ? d : (decimal?)null;

        if (!ReglasFactorServicio.HayQueAnotar(ultimo, factor)) return;

        var sqlInsertar = $"""
            INSERT INTO dbo.FactorServicio (EmpresaId, Servicio, Factor, Usuario, FechaRegistro)
            VALUES (@EmpresaId, @Servicio, @Factor, @Usuario, {HoraPeru.SqlAhora});
            """;
        await using var insertar = new SqlCommand(sqlInsertar, conn, tx);
        insertar.Parameters.AddWithValue("@EmpresaId", empresaId);
        insertar.Parameters.AddWithValue("@Servicio",  servicio);
        insertar.Parameters.Add("@Factor", System.Data.SqlDbType.Decimal).Value = factor;
        insertar.Parameters["@Factor"].Precision = 18;
        insertar.Parameters["@Factor"].Scale = 4;
        insertar.Parameters.AddWithValue("@Usuario", string.IsNullOrWhiteSpace(usuario) ? DBNull.Value : usuario.Trim());
        await insertar.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<FactorServicioRegistro>> ObtenerHistorialFactorAsync(
        int empresaId, string servicio, int maximo, CancellationToken ct = default)
    {
        const string sql = """
            SELECT TOP (@Maximo) FactorServicioId, Servicio, Factor, Usuario, FechaRegistro
            FROM dbo.FactorServicio
            WHERE EmpresaId = @EmpresaId AND Servicio = @Servicio
            ORDER BY FactorServicioId DESC;
            """;

        var items = new List<FactorServicioRegistro>();
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await EsquemaFase2.AsegurarAsync(conn, ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@Maximo",    Math.Max(1, maximo));
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Servicio",  servicio);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(new FactorServicioRegistro
            {
                Id            = reader.GetInt32(0),
                Servicio      = reader.GetString(1),
                Factor        = reader.GetDecimal(2),
                Usuario       = reader.IsDBNull(3) ? null : reader.GetString(3),
                FechaRegistro = reader.GetDateTime(4),
            });
        }
        return items;
    }

    public async Task<IReadOnlyList<(decimal Consumo, decimal Importe)>> ObtenerConsumosAguaAsync(
        int empresaId, CancellationToken ct = default)
    {
        // Las mismas tiendas que muestra la pantalla de agua (padrón activo, situación ACTUAL).
        const string sql = """
            SELECT ISNULL(p.ConsumoAgua, 0), ISNULL(p.Agua, 0)
            FROM dbo.PadronActivo p
            WHERE p.EmpresaId = @EmpresaId
              AND ISNULL(p.Activo, '') <> 'N'
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) = 'ACTUAL'
              AND ISNULL(p.ConsumoAgua, 0) > 0
              AND ISNULL(p.Agua, 0) > 0;
            """;

        var items = new List<(decimal, decimal)>();
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            items.Add((reader.GetDecimal(0), reader.GetDecimal(1)));
        return items;
    }
}
