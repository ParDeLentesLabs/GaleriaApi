using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Services;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class DeudaRepository : BaseRepository, IDeudaRepository
{
    public DeudaRepository(IConfiguration configuration) : base(configuration)
    {
    }

    public async Task<(int Insertadas, int Omitidas, int FueraDeContrato)> GenerarLoteAsync(
        int empresaId, IReadOnlyList<DeudaLinea> lineas, CancellationToken cancellationToken = default)
    {
        // Se lee tambien el Reg y el periodo del contrato: sin Reg la cuota no aparece en
        // Cobranzas (filtra por contrato) y sin el periodo se podian generar cuotas de meses
        // posteriores al fin del contrato, que descuadraban el total impreso en el recibo.
        // El Reg de la linea elige el contrato, como en FoxPro (alquiler.scx graba el reg, el
        // DNI y el nombre del contrato elegido): antes se tomaba el ultimo contrato de la
        // tienda y las cuotas de otro contrato se descartaban como "fuera del periodo" o
        // quedaban con el DNI y el nombre de otro inquilino. Sin Reg manda el vigente.
        const string padronSql = """
            SELECT TOP 1 DNI, RUC, Nombre, Reg, FechaInicio, FechaFin
            FROM dbo.PadronActivo
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(Puesto)) = @Tienda
              AND (@Reg IS NULL OR Reg = @Reg)
              AND ISNULL(Activo,'') <> 'N'
            ORDER BY CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(Situacion, '')))) = 'FUTURO' THEN 1 ELSE 0 END, FechaFin DESC, PadronId DESC;
            -- Se ordena por FechaFin y no por EstadoContrato: dbo.PadronActivo es una vista
            -- SELECT * creada antes de que existiera esa columna, asi que no la expone. Sin Reg
            -- manda el vigente: el firmado a futuro (Situacion FUTURO) va al final.
            """;

        // Evita generar dos veces la cuota del mismo mes para el mismo contrato. Antes bastaba
        // la tienda: si el inquilino anterior dejaba cuotas pendientes, al contrato nuevo se le
        // omitian esos meses. Las cuotas sin Reg (antiguas) siguen contando para no duplicar.
        // Se ignoran las anuladas para poder regenerar una que se dio de baja.
        const string duplicadaSql = """
            SELECT COUNT(1)
            FROM dbo.Movimiento
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(Codigo)) = @Codigo
              AND (@Reg IS NULL OR Reg = @Reg OR Reg IS NULL)
              AND Op    = 'I'
              AND Serie IS NULL
              AND Mes   IS NOT NULL
              AND UPPER(LTRIM(RTRIM(ISNULL(Grupo,'')))) = 'ALQUILER'
              AND Anno  = @Anno
              AND TRY_CAST(Mes AS int) = TRY_CAST(@Mes AS int)
              AND FechaAnu IS NULL;
            """;

        const string insertSql = """
            INSERT INTO dbo.Movimiento
                (EmpresaId, Op, Concepto, Codigo, Reg, Piso,
                 Fecha, FechaVen1, FInicio, FFinal,
                 MontoS, MontoD, Moneda, Grupo,
                 DNI, Afiliado, RUC,
                 Mes, Anno, Estado, FechaCreacion)
            VALUES
                (@EmpresaId, 'I', 'ALQUILER', @Codigo, @Reg, @Piso,
                 @FechaVencimiento, @FechaVencimiento, @FInicio, @FFinal,
                 @MontoS, @MontoD, @Moneda, 'ALQUILER',
                 @DNI, @Afiliado, @RUC,
                 @Mes, @Anno, 0, GETDATE());
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        // Resuelve el contrato una sola vez por tienda y Reg: evita N consultas repetidas para
        // el mismo contrato dentro del mismo lote.
        static string Llave(string tienda, int? reg) => $"{tienda.Trim().ToUpperInvariant()}|{reg}";

        var contratos = lineas
            .Select(l => (Tienda: l.Tienda.Trim(), l.Reg))
            .DistinctBy(c => Llave(c.Tienda, c.Reg))
            .ToList();

        var padronMap = new Dictionary<string, (string? Dni, string? Ruc, string? Afiliado, int? Reg, DateTime? Inicio, DateTime? Fin)>();
        var sinContrato = new List<string>();

        foreach (var (tienda, regLinea) in contratos)
        {
            await using var padronCmd = new SqlCommand(padronSql, connection);
            padronCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            padronCmd.Parameters.AddWithValue("@Tienda", tienda);
            padronCmd.Parameters.AddWithValue("@Reg", (object?)regLinea ?? DBNull.Value);

            await using var pr = await padronCmd.ExecuteReaderAsync(cancellationToken);
            if (!await pr.ReadAsync(cancellationToken))
            {
                sinContrato.Add(regLinea is null ? tienda : $"{tienda} (Reg {regLinea})");
                continue;
            }

            padronMap[Llave(tienda, regLinea)] = (
                pr.IsDBNull(0) ? null : pr.GetString(0),
                pr.IsDBNull(1) ? null : pr.GetString(1),
                pr.IsDBNull(2) ? null : pr.GetString(2),
                pr.IsDBNull(3) ? (int?)null : pr.GetInt32(3),
                pr.IsDBNull(4) ? (DateTime?)null : pr.GetDateTime(4),
                pr.IsDBNull(5) ? (DateTime?)null : pr.GetDateTime(5));
        }

        // Sin contrato activo no hay periodo que validar ni inquilino a quien cobrar: antes la
        // cuota se grababa igual, sin DNI ni nombre, y quedaba como deuda de nadie.
        if (sinContrato.Count > 0)
            throw new ArgumentException(
                $"No hay un contrato activo para: {string.Join(", ", sinContrato)}. No se generó ninguna cuota.");

        const string markPendienteSql = """
            UPDATE dbo.Padron
            SET CancelaAlquiler = 'PENDIENTE'
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(Puesto)) = @Tienda
              AND (@Reg IS NULL OR Reg = @Reg)
              AND ISNULL(Activo, '') <> 'N'
              AND (CancelaAlquiler IS NULL OR CancelaAlquiler = '' OR CancelaAlquiler = 'CANCELADO');
            """;

        // Inserta todo el lote dentro de una transacción para garantizar atomicidad.
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            int inserted = 0;
            int omitidas = 0;
            int fueraDeContrato = 0;
            // Contratos que recibieron cuotas nuevas: solo esos pasan a PENDIENTE.
            var conCuotasNuevas = new Dictionary<string, (string Tienda, int? Reg)>();
            foreach (var linea in lineas)
            {
                var (dni, ruc, afiliado, regPadron, inicio, fin) = padronMap[Llave(linea.Tienda, linea.Reg)];
                var reg = regPadron ?? linea.Reg;

                // El contrato manda: una cuota de un mes que no toca el periodo vigente
                // dejaria al inquilino debiendo meses que no contrato. Para ampliar el
                // plazo hay que renovar, que ya genera las cuotas del periodo nuevo.
                if (inicio.HasValue && fin.HasValue && int.TryParse(linea.Mes, out var mesNum)
                    && !CuotasDelContrato.CubreElMes(inicio.Value, fin.Value, mesNum, linea.Anno))
                {
                    fueraDeContrato++;
                    continue;
                }

                // Comparar el texto tal cual dejaba una cuota de un contrato en "Dólares"
                // (con tilde, que es lo que graba la pantalla de contratos) registrada en
                // soles: el inquilino terminaba debiendo S/ 580 en vez de US$ 580.
                bool esDolares = Monedas.EsDolares(linea.Moneda);

                await using (var dupCmd = new SqlCommand(duplicadaSql, connection, tx))
                {
                    dupCmd.Parameters.AddWithValue("@EmpresaId", linea.EmpresaId);
                    dupCmd.Parameters.AddWithValue("@Codigo", linea.Tienda);
                    dupCmd.Parameters.AddWithValue("@Reg", (object?)reg ?? DBNull.Value);
                    dupCmd.Parameters.AddWithValue("@Mes", linea.Mes);
                    dupCmd.Parameters.AddWithValue("@Anno", linea.Anno);
                    var yaExiste = Convert.ToInt32(await dupCmd.ExecuteScalarAsync(cancellationToken)) > 0;
                    if (yaExiste)
                    {
                        omitidas++;
                        continue;
                    }
                }

                await using var command = new SqlCommand(insertSql, connection, tx);
                command.Parameters.AddWithValue("@EmpresaId", linea.EmpresaId);
                command.Parameters.AddWithValue("@Codigo", linea.Tienda);
                command.Parameters.AddWithValue("@Reg", (object?)reg ?? DBNull.Value);
                command.Parameters.AddWithValue("@Piso", RecortarPiso(linea.Piso, 10));
                command.Parameters.AddWithValue("@FechaVencimiento", linea.FechaVencimiento);
                command.Parameters.AddWithValue("@FInicio", linea.Desde);
                command.Parameters.AddWithValue("@FFinal", linea.Hasta);
                command.Parameters.AddWithValue("@MontoS", esDolares ? DBNull.Value : (object)linea.Importe);
                command.Parameters.AddWithValue("@MontoD", esDolares ? (object)linea.Importe : DBNull.Value);
                // Se guarda ya normalizado ('SOLES' | 'DOLARES'), que es con lo que
                // comparan Cobranzas, Deudores y los reportes.
                command.Parameters.AddWithValue("@Moneda", Monedas.Normalizar(linea.Moneda));
                command.Parameters.AddWithValue("@DNI", (object?)dni ?? DBNull.Value);
                command.Parameters.AddWithValue("@Afiliado", (object?)afiliado ?? DBNull.Value);
                command.Parameters.AddWithValue("@RUC", (object?)ruc ?? DBNull.Value);
                command.Parameters.AddWithValue("@Mes", linea.Mes);
                command.Parameters.AddWithValue("@Anno", linea.Anno);
                var filas = await command.ExecuteNonQueryAsync(cancellationToken);
                inserted += filas;
                if (filas > 0)
                    conCuotasNuevas[Llave(linea.Tienda, reg)] = (linea.Tienda, reg);
            }

            // El contrato que recibió cuotas nuevas queda con alquiler PENDIENTE (si ya lo
            // estaba no se toca). Antes se marcaban todos los contratos activos de la tienda,
            // aunque no se hubiera generado nada.
            foreach (var (tienda, reg) in conCuotasNuevas.Values)
            {
                await using var markCmd = new SqlCommand(markPendienteSql, connection, tx);
                markCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                markCmd.Parameters.AddWithValue("@Tienda", tienda);
                markCmd.Parameters.AddWithValue("@Reg", (object?)reg ?? DBNull.Value);
                await markCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            await tx.CommitAsync(cancellationToken);
            return (inserted, omitidas, fueraDeContrato);
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }

    /// <summary>
    /// El piso del contrato puede ser más largo que la columna: CtaCte.Piso es nvarchar(20) y
    /// Movimiento.Piso nvarchar(10). Sin recortar, una tienda con un piso largo hacía fallar
    /// la generación de todo el lote.
    /// </summary>
    private static object RecortarPiso(string? piso, int largo)
    {
        if (string.IsNullOrWhiteSpace(piso)) return DBNull.Value;
        var limpio = piso.Trim();
        return limpio.Length <= largo ? limpio : limpio[..largo];
    }

    /// <summary>
    /// Cuota de Cobranza que corresponde a cada cargo. La generación de mantenimiento, energía y
    /// agua no guarda el número de recibo en la cuota: se enlazan por tienda, concepto, mes y año
    /// (la misma llave con que Gastos de Mantenimiento muestra si el mes ya se cobró).
    /// </summary>
    private static string SqlCargosConCuota(string filtro, bool bloquear) => $"""
        SELECT c.CtaCteId, c.Recibo, c.Puesto,
               ISNULL(NULLIF(LTRIM(RTRIM(c.Nombre)), ''), pn.Nombre),
               c.Reg, c.Piso, c.Grupo, c.CConcepto,
               c.Mes, c.Anno, c.MontoD, c.Moneda, c.Concepto,
               q.MovimientoId, ISNULL(q.MontoS, 0), ISNULL(q.Pagado, 0),
               CAST(CASE WHEN q.MovimientoId IS NOT NULL
                          AND (q.Estado = 1 OR NULLIF(LTRIM(RTRIM(q.Recibo)), '') IS NOT NULL)
                         THEN 1 ELSE 0 END AS bit),
               ISNULL(q.Descontado, 0),
               NULLIF(LTRIM(RTRIM(ISNULL(c.ReciboCan, ''))), '')
        FROM dbo.CtaCte c {(bloquear ? "WITH (UPDLOCK, ROWLOCK)" : "")}
        OUTER APPLY (
            SELECT TOP 1 m.MovimientoId, m.MontoS, CAST(ISNULL(m.Estado, 0) AS int) AS Estado, m.Recibo,
                   (SELECT SUM(pc.Monto) FROM dbo.PagoCuota pc
                    WHERE pc.EmpresaId = m.EmpresaId AND pc.CuotaId = m.MovimientoId
                      AND pc.Anulado = 0) AS Pagado,
                   (SELECT SUM(dc.Descuento) FROM dbo.DescuentoCuota dc
                    WHERE dc.EmpresaId = m.EmpresaId AND dc.CuotaId = m.MovimientoId
                      AND dc.Anulado = 0) AS Descontado
            FROM dbo.Movimiento m {(bloquear ? "WITH (UPDLOCK, ROWLOCK)" : "")}
            WHERE UPPER(LTRIM(RTRIM(ISNULL(c.Grupo, '')))) = 'MANTENIMIENTO'
              AND m.EmpresaId = c.EmpresaId
              AND m.Op = 'I'
              AND m.Serie IS NULL
              AND UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))) = 'MANTENIMIENTO'
              AND LTRIM(RTRIM(ISNULL(m.Codigo, ''))) = LTRIM(RTRIM(c.Puesto))
              AND UPPER(LTRIM(RTRIM(ISNULL(m.Concepto, '')))) = UPPER(LTRIM(RTRIM(ISNULL(c.Concepto, ''))))
              AND TRY_CAST(m.Mes AS int) = TRY_CAST(c.Mes AS int)
              AND m.Anno = c.Anno
              AND (ISNULL(c.Reg, 0) = 0 OR m.Reg IS NULL OR m.Reg = c.Reg)
            ORDER BY m.MovimientoId DESC
        ) q
        -- La generación web no guarda el nombre en CtaCte: se toma el del cliente del contrato.
        OUTER APPLY (
            SELECT TOP 1 NULLIF(ISNULL(NULLIF(LTRIM(RTRIM(i.Nombre)), ''), LTRIM(RTRIM(p.Nombre))), '') AS Nombre
            FROM dbo.PadronActivo p
            LEFT JOIN dbo.Inquilino i ON i.InquilinoId = p.InquilinoId
            WHERE p.EmpresaId = c.EmpresaId
              AND LTRIM(RTRIM(p.Puesto)) = LTRIM(RTRIM(c.Puesto))
              AND (ISNULL(c.Reg, 0) = 0 OR p.Reg = c.Reg)
            ORDER BY CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) = 'FUTURO' THEN 1 ELSE 0 END, p.PadronId DESC
        ) pn
        WHERE c.EmpresaId = @EmpresaId
          AND {filtro}
        ORDER BY TRY_CAST(c.Recibo AS INT), c.Puesto;
        """;

    private static CtaCteFila LeerCargo(SqlDataReader r) => new()
    {
        Id             = r.GetInt32(0),
        Recibo         = r.IsDBNull(1)  ? string.Empty : r.GetString(1),
        Puesto         = r.GetString(2),
        Nombre         = r.IsDBNull(3)  ? null : r.GetString(3),
        Reg            = r.IsDBNull(4)  ? null : r.GetInt32(4),
        Piso           = r.IsDBNull(5)  ? null : r.GetString(5),
        Grupo          = r.IsDBNull(6)  ? null : r.GetString(6),
        CConcepto      = r.IsDBNull(7)  ? null : r.GetString(7),
        Mes            = r.IsDBNull(8)  ? null : r.GetString(8),
        Anno           = r.IsDBNull(9)  ? null : r.GetInt32(9),
        MontoD         = r.IsDBNull(10) ? 0m   : r.GetDecimal(10),
        Moneda         = r.IsDBNull(11) ? null : r.GetString(11),
        Concepto       = r.IsDBNull(12) ? null : r.GetString(12),
        CuotaId        = r.IsDBNull(13) ? null : r.GetInt32(13),
        MontoCuota     = r.GetDecimal(14),
        Pagado         = r.GetDecimal(15),
        CuotaCancelada = r.GetBoolean(16),
        Descontado     = r.GetDecimal(17),
        ReciboCan      = r.IsDBNull(18) ? null : r.GetString(18),
    };

    public async Task<IReadOnlyList<CtaCteFila>> BuscarCtaCteRangoAsync(
        int empresaId, string reciboDesde, string reciboHasta, CancellationToken cancellationToken = default)
    {
        var sql = SqlCargosConCuota("""
            TRY_CAST(c.Recibo AS INT) IS NOT NULL
              AND TRY_CAST(c.Recibo AS INT) >= TRY_CAST(@RecDesde AS INT)
              AND TRY_CAST(c.Recibo AS INT) <= TRY_CAST(@RecHasta AS INT)
            """, bloquear: false);

        var list = new List<CtaCteFila>();
        await using var conn = CreateConnection();
        await conn.OpenAsync(cancellationToken);
        await EsquemaDescuentos.AsegurarAsync(conn, cancellationToken);
        await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 30 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@RecDesde",  reciboDesde);
        cmd.Parameters.AddWithValue("@RecHasta",  reciboHasta);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await r.ReadAsync(cancellationToken))
            list.Add(LeerCargo(r));
        return list;
    }

    public async Task<EliminacionCtaCte> EliminarCtaCteAsync(
        int empresaId, IReadOnlyList<int> ids, CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0) return new EliminacionCtaCte(0, 0, 0m);

        var paramNames = ids.Select((_, i) => $"@Id{i}").ToArray();
        var lista = string.Join(',', paramNames);

        await using var conn = CreateConnection();
        await conn.OpenAsync(cancellationToken);
        await EsquemaDescuentos.AsegurarAsync(conn, cancellationToken);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(cancellationToken);

        try
        {
            // 1. Los cargos con su cuota, bloqueados hasta el final: un cobro que llegue mientras
            //    tanto espera y ya no encuentra la cuota.
            var cargos = new List<CtaCteFila>();
            await using (var cmd = new SqlCommand(SqlCargosConCuota($"c.CtaCteId IN ({lista})", bloquear: true), conn, tx)
                         { CommandTimeout = 30 })
            {
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                for (int i = 0; i < ids.Count; i++)
                    cmd.Parameters.AddWithValue(paramNames[i], ids[i]);
                await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
                while (await r.ReadAsync(cancellationToken))
                    cargos.Add(LeerCargo(r));
            }

            // 2. Nada que ya tenga cobros o descuento: borrarlo dejaría recibos pagados sin deuda.
            var bloqueados = cargos.Where(c => !c.Eliminable).ToList();
            if (bloqueados.Count > 0)
                throw new InvalidOperationException(
                    "No se eliminó nada. " + string.Join(" ", bloqueados.Take(5).Select(MotivoBloqueo))
                    + (bloqueados.Count > 5 ? $" Y {bloqueados.Count - 5} más." : string.Empty));

            // 3. La cuota de Cobranza y el saldo que sumó su generación.
            const string borrarCuotaSql = """
                DELETE FROM dbo.Movimiento
                WHERE MovimientoId = @CuotaId
                  AND EmpresaId = @EmpresaId
                  AND Op = 'I'
                  AND Serie IS NULL
                  AND ISNULL(Estado, 0) = 0
                  AND Recibo IS NULL;
                """;

            const string revertirSaldoSql = """
                UPDATE dbo.SituacionActual
                SET SaldoSoles = ISNULL(SaldoSoles, 0) - @Monto
                WHERE EmpresaId = @EmpresaId
                  AND LTRIM(RTRIM(Tienda)) = @Puesto
                  AND Reg = @Reg;
                """;

            int cuotas = 0;
            decimal saldo = 0m;
            foreach (var c in cargos.Where(c => c.CuotaId is not null))
            {
                await using (var cmd = new SqlCommand(borrarCuotaSql, conn, tx))
                {
                    cmd.Parameters.AddWithValue("@CuotaId", c.CuotaId!.Value);
                    cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                    if (await cmd.ExecuteNonQueryAsync(cancellationToken) != 1)
                        throw new InvalidOperationException(
                            $"La deuda del recibo {c.Recibo} cambió mientras se eliminaba. Vuelva a buscar.");
                }
                cuotas++;

                await using (var cmd = new SqlCommand(revertirSaldoSql, conn, tx))
                {
                    cmd.Parameters.AddWithValue("@Monto", c.MontoCuota);
                    cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                    cmd.Parameters.AddWithValue("@Puesto", c.Puesto.Trim());
                    cmd.Parameters.AddWithValue("@Reg", c.Reg ?? 0);
                    if (await cmd.ExecuteNonQueryAsync(cancellationToken) > 0)
                        saldo += c.MontoCuota;
                }
            }

            // 4. Los cargos.
            int eliminados;
            await using (var cmd = new SqlCommand(
                $"DELETE FROM dbo.CtaCte WHERE EmpresaId = @EmpresaId AND CtaCteId IN ({lista});", conn, tx)
                { CommandTimeout = 30 })
            {
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                for (int i = 0; i < ids.Count; i++)
                    cmd.Parameters.AddWithValue(paramNames[i], ids[i]);
                eliminados = await cmd.ExecuteNonQueryAsync(cancellationToken);
            }

            await tx.CommitAsync(cancellationToken);
            return new EliminacionCtaCte(eliminados, cuotas, saldo);
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }

    /// <summary>
    /// Cuotas de alquiler con lo cobrado (PagoCuota) y lo descontado (DescuentoCuota) de cada una.
    /// Con <paramref name="bloquear"/> las filas quedan tomadas hasta el final de la transacción:
    /// un cobro que llegue mientras tanto espera y ya encuentra la cuota corregida o borrada.
    /// </summary>
    private static string SqlCuotasAlquiler(string filtro, bool bloquear) => $"""
        SELECT m.MovimientoId, LTRIM(RTRIM(ISNULL(m.Codigo, ''))), m.Reg, m.Mes, m.Anno,
               ISNULL(m.FechaVen1, m.Fecha), m.FInicio, m.FFinal, m.Moneda, m.MontoS, m.MontoD,
               ISNULL((SELECT SUM(pc.Monto) FROM dbo.PagoCuota pc
                       WHERE pc.EmpresaId = m.EmpresaId AND pc.CuotaId = m.MovimientoId
                         AND pc.Anulado = 0), 0),
               ISNULL((SELECT SUM(dc.Descuento) FROM dbo.DescuentoCuota dc
                       WHERE dc.EmpresaId = m.EmpresaId AND dc.CuotaId = m.MovimientoId
                         AND dc.Anulado = 0), 0),
               m.Estado,
               NULLIF(LTRIM(RTRIM(ISNULL(m.Recibo, ''))), '')
        FROM dbo.Movimiento m {(bloquear ? "WITH (UPDLOCK, ROWLOCK)" : "")}
        WHERE m.EmpresaId = @EmpresaId
          AND m.Op = 'I'
          AND m.Serie IS NULL
          AND m.Mes IS NOT NULL
          AND UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))) = 'ALQUILER'
          AND m.FechaAnu IS NULL
          AND {filtro}
        ORDER BY m.Anno, TRY_CAST(m.Mes AS int), m.MovimientoId;
        """;

    private static CuotaAlquiler LeerCuotaAlquiler(SqlDataReader r)
    {
        var moneda = Monedas.Normalizar(r.IsDBNull(8) ? null : r.GetString(8));
        decimal? montoS = r.IsDBNull(9) ? null : r.GetDecimal(9);
        decimal? montoD = r.IsDBNull(10) ? null : r.GetDecimal(10);
        return new CuotaAlquiler
        {
            Id               = r.GetInt32(0),
            Tienda           = r.GetString(1),
            Reg              = r.IsDBNull(2) ? null : r.GetInt32(2),
            Mes              = r.IsDBNull(3) || !int.TryParse(r.GetString(3), out var mes) ? null : mes,
            Anno             = r.IsDBNull(4) ? null : r.GetInt32(4),
            FechaVencimiento = r.IsDBNull(5) ? null : r.GetDateTime(5),
            Desde            = r.IsDBNull(6) ? null : r.GetDateTime(6),
            Hasta            = r.IsDBNull(7) ? null : r.GetDateTime(7),
            Moneda           = moneda,
            // La columna de su moneda y la otra de respaldo para los registros antiguos, como Cobranza.
            Importe          = moneda == Monedas.Dolares
                ? (montoD is > 0 ? montoD.Value : montoS ?? 0m)
                : montoS ?? montoD ?? 0m,
            Pagado           = r.GetDecimal(11),
            Descontado       = r.GetDecimal(12),
            Cancelada        = r.GetBoolean(13),
            Recibo           = r.IsDBNull(14) ? null : r.GetString(14),
        };
    }

    public async Task<IReadOnlyList<CuotaAlquiler>> ListarCuotasAlquilerAsync(
        int empresaId, string tienda, int reg, CancellationToken cancellationToken = default)
    {
        var sql = SqlCuotasAlquiler("LTRIM(RTRIM(m.Codigo)) = @Tienda AND m.Reg = @Reg", bloquear: false);

        var list = new List<CuotaAlquiler>();
        await using var conn = CreateConnection();
        await conn.OpenAsync(cancellationToken);
        await EsquemaDescuentos.AsegurarAsync(conn, cancellationToken);
        await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 30 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Tienda", tienda.Trim());
        cmd.Parameters.AddWithValue("@Reg", reg);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await r.ReadAsync(cancellationToken))
            list.Add(LeerCuotaAlquiler(r));
        return list;
    }

    /// <summary>
    /// Lee y bloquea las cuotas pedidas. Si falta alguna o alguna ya tiene cobros o descuento,
    /// no se toca nada: corregirla dejaría recibos emitidos que no cuadran con la deuda.
    /// </summary>
    private static async Task<List<CuotaAlquiler>> TomarCuotasModificablesAsync(
        SqlConnection conn, SqlTransaction tx, int empresaId, IReadOnlyList<int> ids, string accion,
        CancellationToken cancellationToken)
    {
        var paramNames = ids.Select((_, i) => $"@Id{i}").ToArray();
        var cuotas = new List<CuotaAlquiler>();
        await using (var cmd = new SqlCommand(
            SqlCuotasAlquiler($"m.MovimientoId IN ({string.Join(',', paramNames)})", bloquear: true), conn, tx)
            { CommandTimeout = 30 })
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            for (int i = 0; i < ids.Count; i++)
                cmd.Parameters.AddWithValue(paramNames[i], ids[i]);
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
                cuotas.Add(LeerCuotaAlquiler(r));
        }

        if (cuotas.Count != ids.Count)
            throw new InvalidOperationException(
                $"No se {accion} nada: alguna cuota ya no existe o no es de alquiler. Vuelva a elegir el contrato.");

        var bloqueadas = cuotas.Where(c => !c.Modificable).ToList();
        if (bloqueadas.Count > 0)
            throw new InvalidOperationException(
                $"No se {accion} nada. " + string.Join(" ", bloqueadas.Take(5).Select(MotivoCuotaBloqueada))
                + (bloqueadas.Count > 5 ? $" Y {bloqueadas.Count - 5} más." : string.Empty));

        return cuotas;
    }

    private static string MotivoCuotaBloqueada(CuotaAlquiler c)
    {
        var cuota = c.Mes is null || c.Anno is null ? $"La cuota {c.Id}" : $"La cuota {c.Mes:00}/{c.Anno}";
        return c.EstadoCobro switch
        {
            "COBRADA"       => $"{cuota} ya está cobrada.",
            "A_CUENTA"      => $"{cuota} tiene pagos a cuenta: anule esos cobros primero.",
            "CON_DESCUENTO" => $"{cuota} tiene un descuento aplicado: quítelo en Descuentos primero.",
            _               => $"{cuota} no se puede cambiar.",
        };
    }

    public async Task<int> ModificarCuotasAlquilerAsync(
        int empresaId, IReadOnlyList<CuotaAlquilerCambio> cambios, CancellationToken cancellationToken = default)
    {
        if (cambios.Count == 0) return 0;

        // El importe va a la columna de su moneda y la otra queda vacía: así lo graba la
        // generación y así lo leen Cobranza, Deudores e Impuestos.
        const string updateSql = """
            UPDATE dbo.Movimiento
            SET MontoS    = @MontoS,
                MontoD    = @MontoD,
                Moneda    = @Moneda,
                Fecha     = @FechaVen,
                FechaVen1 = @FechaVen,
                FechaMod  = @Hoy
            WHERE MovimientoId = @Id
              AND EmpresaId = @EmpresaId
              AND Op = 'I'
              AND Serie IS NULL
              AND ISNULL(Estado, 0) = 0
              AND Recibo IS NULL;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(cancellationToken);
        await EsquemaDescuentos.AsegurarAsync(conn, cancellationToken);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(cancellationToken);
        try
        {
            await TomarCuotasModificablesAsync(
                conn, tx, empresaId, cambios.Select(c => c.Id).ToList(), "cambió", cancellationToken);

            int modificadas = 0;
            foreach (var c in cambios)
            {
                var dolares = Monedas.EsDolares(c.Moneda);
                await using var cmd = new SqlCommand(updateSql, conn, tx);
                cmd.Parameters.AddWithValue("@Id", c.Id);
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                cmd.Parameters.AddWithValue("@MontoS", dolares ? DBNull.Value : c.Importe);
                cmd.Parameters.AddWithValue("@MontoD", dolares ? c.Importe : DBNull.Value);
                cmd.Parameters.AddWithValue("@Moneda", Monedas.Normalizar(c.Moneda));
                cmd.Parameters.AddWithValue("@FechaVen", c.FechaVencimiento.Date);
                cmd.Parameters.AddWithValue("@Hoy", HoraPeru.Hoy());
                modificadas += await cmd.ExecuteNonQueryAsync(cancellationToken);
            }

            await tx.CommitAsync(cancellationToken);
            return modificadas;
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<int> EliminarCuotasAlquilerAsync(
        int empresaId, IReadOnlyList<int> ids, CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0) return 0;

        const string borrarSql = """
            DELETE FROM dbo.Movimiento
            WHERE MovimientoId = @Id
              AND EmpresaId = @EmpresaId
              AND Op = 'I'
              AND Serie IS NULL
              AND ISNULL(Estado, 0) = 0
              AND Recibo IS NULL;
            """;

        // Sin cuotas pendientes el contrato queda con el alquiler al día, como cuando se cobra
        // la última (CobranzaRepository marca CANCELADO con la misma condición).
        const string recalcularSql = """
            UPDATE dbo.Padron
            SET CancelaAlquiler = CASE WHEN EXISTS (
                    SELECT 1 FROM dbo.Movimiento m
                    WHERE m.EmpresaId = @EmpresaId
                      AND LTRIM(RTRIM(m.Codigo)) = @Tienda
                      AND (m.Reg = @Reg OR m.Reg IS NULL)
                      AND UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))) = 'ALQUILER'
                      AND m.Op = 'I'
                      AND m.Serie IS NULL
                      AND m.Mes IS NOT NULL
                      AND m.Recibo IS NULL
                      AND ISNULL(m.Estado, 0) = 0
                      AND m.FechaAnu IS NULL)
                THEN 'PENDIENTE' ELSE 'CANCELADO' END
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(Puesto)) = @Tienda
              AND Reg = @Reg
              AND ISNULL(Activo, '') <> 'N';
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(cancellationToken);
        await EsquemaDescuentos.AsegurarAsync(conn, cancellationToken);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(cancellationToken);
        try
        {
            var cuotas = await TomarCuotasModificablesAsync(conn, tx, empresaId, ids, "eliminó", cancellationToken);

            int eliminadas = 0;
            foreach (var c in cuotas)
            {
                await using var cmd = new SqlCommand(borrarSql, conn, tx);
                cmd.Parameters.AddWithValue("@Id", c.Id);
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                eliminadas += await cmd.ExecuteNonQueryAsync(cancellationToken);
            }

            foreach (var (tienda, reg) in cuotas
                         .Where(c => c.Reg is not null)
                         .Select(c => (c.Tienda, Reg: c.Reg!.Value))
                         .Distinct())
            {
                await using var cmd = new SqlCommand(recalcularSql, conn, tx);
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                cmd.Parameters.AddWithValue("@Tienda", tienda);
                cmd.Parameters.AddWithValue("@Reg", reg);
                await cmd.ExecuteNonQueryAsync(cancellationToken);
            }

            await tx.CommitAsync(cancellationToken);
            return eliminadas;
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static string MotivoBloqueo(CtaCteFila c) => c.EstadoCobro switch
    {
        "COBRADA"       => $"El recibo {c.Recibo} (tienda {c.Puesto.Trim()}) ya está cobrado.",
        "A_CUENTA"      => $"El recibo {c.Recibo} (tienda {c.Puesto.Trim()}) tiene pagos a cuenta por S/ {c.Pagado:N2}; anule esos cobros primero.",
        "CON_DESCUENTO" => $"El recibo {c.Recibo} (tienda {c.Puesto.Trim()}) tiene un descuento aplicado; quítelo en Descuentos primero.",
        _               => $"El recibo {c.Recibo} (tienda {c.Puesto.Trim()}) no se puede eliminar.",
    };
}
