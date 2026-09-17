using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>
/// Descuentos por inicio de contrato a mitad de mes.
/// <para>Aplicar un descuento rebaja la cuota de mantenimiento que se cobra (Movimiento) y el
/// saldo de SituacionActual, y lo registra en dbo.Descuento (uno por contrato) y
/// dbo.DescuentoCuota (qué cuota se rebajó y cuánto). El cargo emitido en CtaCte no se toca:
/// sigue siendo el importe generado, y el estado de cuenta muestra el descuento aparte.</para>
/// </summary>
public sealed class DescuentoRepository : BaseRepository, IDescuentoRepository
{
    private const int LargoTienda = 20;
    private const int LargoInquilino = 60;
    private const int LargoUsuario = 100;

    public DescuentoRepository(IConfiguration configuration) : base(configuration) { }

    public async Task<IReadOnlyList<Descuento>> ListarPorEmpresaAsync(int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT DescuentoId, EmpresaId, Tienda, Reg, Inquilino, FechaInicio,
                   DescuentoMant, DescuentoArb, PagoMensual, TotalMensual, Activo,
                   Aplicado, Mes, Anno, FechaAplicacion, Usuario
            FROM dbo.Descuento
            WHERE EmpresaId = @EmpresaId
            ORDER BY Tienda, DescuentoId;
            """;

        var list = new List<Descuento>();
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await EsquemaDescuentos.AsegurarAsync(conn, ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new Descuento
            {
                DescuentoId     = r.GetInt32(0),
                EmpresaId       = r.GetInt32(1),
                Tienda          = r.GetString(2),
                Reg             = r.IsDBNull(3)  ? null : r.GetInt32(3),
                Inquilino       = r.IsDBNull(4)  ? null : r.GetString(4),
                FechaInicio     = r.IsDBNull(5)  ? null : r.GetDateTime(5),
                DescuentoMant   = r.GetDecimal(6),
                DescuentoArb    = r.GetDecimal(7),
                PagoMensual     = r.IsDBNull(8)  ? null : r.GetDecimal(8),
                TotalMensual    = r.IsDBNull(9)  ? null : r.GetDecimal(9),
                Activo          = r.GetBoolean(10),
                Aplicado        = r.GetBoolean(11),
                Mes             = r.IsDBNull(12) ? null : r.GetByte(12),
                Anno            = r.IsDBNull(13) ? null : r.GetInt16(13),
                FechaAplicacion = r.IsDBNull(14) ? null : r.GetDateTime(14),
                Usuario         = r.IsDBNull(15) ? null : r.GetString(15),
            });
        }
        return list;
    }

    // ── cálculo ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Contratos del mes que empiezan después del día 1. Una renovación empieza el día en que
    /// termina el contrato anterior de la tienda (PadronRepository.RenovarAsync): si el
    /// anterior es del mismo inquilino la tienda no estuvo libre.
    /// </summary>
    private const string SqlContratos = """
        SELECT p.PadronId, LTRIM(RTRIM(p.Puesto)) AS Puesto, p.Reg,
               ISNULL(NULLIF(LTRIM(RTRIM(i.Nombre)), ''), ISNULL(p.Nombre, '')) AS Inquilino,
               ISNULL(p.PisoTexto, '') AS Piso,
               p.FechaInicio,
               CASE WHEN EXISTS (
                    SELECT 1 FROM dbo.PadronActivo ant
                    WHERE ant.EmpresaId = p.EmpresaId
                      AND LTRIM(RTRIM(ant.Puesto)) = LTRIM(RTRIM(p.Puesto))
                      AND ant.PadronId <> p.PadronId
                      AND ant.FechaInicio < p.FechaInicio
                      AND ant.FechaFin = p.FechaInicio
                      AND NOT (ant.InquilinoId IS NOT NULL AND p.InquilinoId IS NOT NULL
                               AND ant.InquilinoId <> p.InquilinoId)
                      AND NOT (NULLIF(LTRIM(RTRIM(ant.DNI)), '') IS NOT NULL
                               AND NULLIF(LTRIM(RTRIM(p.DNI)), '') IS NOT NULL
                               AND LTRIM(RTRIM(ant.DNI)) <> LTRIM(RTRIM(p.DNI))))
                    THEN 1 ELSE 0 END AS EsRenovacion,
               d.DescuentoId, d.Aplicado, d.DescuentoMant, d.FechaAplicacion, d.Usuario
        FROM dbo.PadronActivo p
        LEFT JOIN dbo.Inquilino i ON i.InquilinoId = p.InquilinoId
        OUTER APPLY (
            SELECT TOP 1 x.DescuentoId, x.Aplicado, x.DescuentoMant, x.FechaAplicacion, x.Usuario
            FROM dbo.Descuento x
            WHERE x.EmpresaId = p.EmpresaId AND x.Reg = p.Reg
            ORDER BY x.Aplicado DESC, x.DescuentoId DESC
        ) d
        WHERE p.EmpresaId = @EmpresaId
          AND p.Reg IS NOT NULL
          AND p.FechaInicio IS NOT NULL
          AND MONTH(p.FechaInicio) = @Mes
          AND YEAR(p.FechaInicio)  = @Anno
          AND DAY(p.FechaInicio)   > 1
          AND ISNULL(p.Activo, '') <> 'N'
          AND (@Reg IS NULL OR p.Reg = @Reg)
        ORDER BY p.FechaInicio, p.Puesto, p.Reg;
        """;

    /// <summary>
    /// Cuotas de mantenimiento (el concepto, no la luz ni el agua) de esos contratos desde el
    /// mes de inicio. Se cruza por tienda y contrato, igual que Cobranza.
    /// </summary>
    private static string SqlCuotas(bool bloquear) => $"""
        SELECT m.MovimientoId, m.Reg, TRY_CAST(m.Mes AS int) AS Mes, m.Anno,
               ISNULL(m.MontoS, 0) AS Monto,
               ISNULL((SELECT SUM(pc.Monto) FROM dbo.PagoCuota pc
                       WHERE pc.EmpresaId = m.EmpresaId AND pc.CuotaId = m.MovimientoId
                         AND pc.Anulado = 0), 0) AS Pagado,
               CAST(CASE WHEN ISNULL(m.Estado, 0) = 1 OR NULLIF(LTRIM(RTRIM(m.Recibo)), '') IS NOT NULL
                         THEN 1 ELSE 0 END AS bit) AS Cancelada,
               ISNULL((SELECT SUM(dc.Descuento) FROM dbo.DescuentoCuota dc
                       WHERE dc.EmpresaId = m.EmpresaId AND dc.CuotaId = m.MovimientoId
                         AND dc.Anulado = 0), 0) AS Descontado,
               (SELECT TOP 1 LTRIM(RTRIM(pc.Recibo)) FROM dbo.PagoCuota pc
                WHERE pc.EmpresaId = m.EmpresaId AND pc.CuotaId = m.MovimientoId AND pc.Anulado = 0
                ORDER BY pc.Fecha DESC, pc.PagoCuotaId DESC) AS UltimoRecibo
        FROM dbo.Movimiento m {(bloquear ? "WITH (UPDLOCK, ROWLOCK)" : "")}
        JOIN dbo.PadronActivo p
          ON p.EmpresaId = m.EmpresaId
         AND p.Reg = m.Reg
         AND LTRIM(RTRIM(p.Puesto)) = LTRIM(RTRIM(m.Codigo))
        WHERE m.EmpresaId = @EmpresaId
          AND p.FechaInicio IS NOT NULL
          AND MONTH(p.FechaInicio) = @Mes
          AND YEAR(p.FechaInicio)  = @Anno
          AND DAY(p.FechaInicio)   > 1
          AND ISNULL(p.Activo, '') <> 'N'
          AND (@Reg IS NULL OR p.Reg = @Reg)
          AND m.Op = 'I'
          AND m.Serie IS NULL
          AND m.FechaAnu IS NULL
          AND UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))) = 'MANTENIMIENTO'
          AND UPPER(LTRIM(RTRIM(ISNULL(m.Concepto, '')))) LIKE 'MANTENIMIENTO%'
          AND UPPER(ISNULL(m.Moneda, 'SOLES')) = 'SOLES'
          AND m.Anno * 100 + TRY_CAST(m.Mes AS int) >= @Anno * 100 + @Mes
        ORDER BY m.Reg, m.Anno, TRY_CAST(m.Mes AS int), m.MovimientoId;
        """;

    private const string SqlDetalleAplicado = """
        SELECT dc.DescuentoId, dc.CuotaId, ISNULL(dc.Mes, 0), ISNULL(dc.Anno, 0), dc.Descuento, dc.CerroCuota
        FROM dbo.DescuentoCuota dc
        JOIN dbo.Descuento d ON d.DescuentoId = dc.DescuentoId
        JOIN dbo.PadronActivo p ON p.EmpresaId = d.EmpresaId AND p.Reg = d.Reg
        WHERE dc.EmpresaId = @EmpresaId
          AND dc.Anulado = 0
          AND p.FechaInicio IS NOT NULL
          AND MONTH(p.FechaInicio) = @Mes
          AND YEAR(p.FechaInicio)  = @Anno
          AND (@Reg IS NULL OR p.Reg = @Reg)
        ORDER BY dc.DescuentoId, dc.DescuentoCuotaId;
        """;

    public async Task<IReadOnlyList<DescuentoProRataFila>> CalcularProRataAsync(
        int empresaId, int mes, int anno, CancellationToken ct = default)
    {
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await EsquemaDescuentos.AsegurarAsync(conn, ct);
        var lectura = await LeerContratosAsync(conn, null, empresaId, mes, anno, null, bloquear: false, ct);
        return lectura.Contratos;
    }

    private sealed record CuotaLeida(CuotaDescontable Cuota, int Reg, string? UltimoRecibo);

    /// <param name="UltimosRecibos">Último recibo que pagó cada cuota, para cancelarla si el descuento la salda.</param>
    private sealed record LecturaContratos(
        IReadOnlyList<DescuentoProRataFila> Contratos,
        IReadOnlyDictionary<int, string> UltimosRecibos);

    private static async Task<LecturaContratos> LeerContratosAsync(
        SqlConnection conn, SqlTransaction? tx, int empresaId, int mes, int anno, int? reg,
        bool bloquear, CancellationToken ct)
    {
        var sql = SqlContratos + "\n" + SqlCuotas(bloquear) + "\n" + SqlDetalleAplicado;
        await using var cmd = new SqlCommand(sql, conn, tx) { CommandTimeout = 60 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Mes", mes);
        cmd.Parameters.AddWithValue("@Anno", anno);
        cmd.Parameters.AddWithValue("@Reg", reg.HasValue ? reg.Value : DBNull.Value);

        var contratos = new List<(DescuentoProRataFila Fila, int? DescuentoId, bool Aplicado, decimal Monto,
                                  DateTime? Fecha, string? Usuario)>();
        var cuotas = new List<CuotaLeida>();
        var detalle = new Dictionary<int, List<DescuentoCuotaAplicada>>();

        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
            {
                contratos.Add((
                    new DescuentoProRataFila
                    {
                        PadronId     = r.GetInt32(0),
                        Tienda       = r.GetString(1),
                        Reg          = r.GetInt32(2),
                        Inquilino    = r.GetString(3),
                        Piso         = r.GetString(4),
                        FechaInicio  = r.GetDateTime(5),
                        EsRenovacion = r.GetInt32(6) == 1,
                    },
                    r.IsDBNull(7) ? null : r.GetInt32(7),
                    !r.IsDBNull(8) && r.GetBoolean(8),
                    r.IsDBNull(9) ? 0m : r.GetDecimal(9),
                    r.IsDBNull(10) ? null : r.GetDateTime(10),
                    r.IsDBNull(11) ? null : r.GetString(11)));
            }

            await r.NextResultAsync(ct);
            while (await r.ReadAsync(ct))
            {
                if (r.IsDBNull(2) || r.IsDBNull(3)) continue;
                cuotas.Add(new CuotaLeida(
                    new CuotaDescontable(
                        CuotaId:    r.GetInt32(0),
                        Mes:        r.GetInt32(2),
                        Anno:       r.GetInt32(3),
                        Monto:      r.GetDecimal(4),
                        Pagado:     r.GetDecimal(5),
                        Cancelada:  r.GetBoolean(6),
                        Descontado: r.GetDecimal(7)),
                    r.GetInt32(1),
                    r.IsDBNull(8) ? null : r.GetString(8)));
            }

            await r.NextResultAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var id = r.GetInt32(0);
                if (!detalle.TryGetValue(id, out var lista))
                    detalle[id] = lista = [];
                lista.Add(new DescuentoCuotaAplicada(
                    CuotaId:    r.GetInt32(1),
                    Mes:        Convert.ToInt32(r.GetValue(2)),
                    Anno:       Convert.ToInt32(r.GetValue(3)),
                    Descuento:  r.GetDecimal(4),
                    CerroCuota: r.GetBoolean(5)));
            }
        }

        var ultimosRecibos = cuotas.Where(c => c.UltimoRecibo is not null)
                                   .ToDictionary(c => c.Cuota.CuotaId, c => c.UltimoRecibo!);

        var porReg = cuotas.GroupBy(c => c.Reg).ToDictionary(g => g.Key, g => g.Select(c => c.Cuota).ToList());

        var filas = contratos.Select(c =>
        {
            DescuentoRegistrado? registrado = null;
            if (c.DescuentoId is int id)
            {
                registrado = new DescuentoRegistrado
                {
                    DescuentoId     = id,
                    Aplicado        = c.Aplicado,
                    Monto           = c.Monto,
                    FechaAplicacion = c.Fecha,
                    Usuario         = c.Usuario,
                    Cuotas          = detalle.TryGetValue(id, out var d) ? d : [],
                };
            }

            return c.Fila with
            {
                Cuotas     = porReg.TryGetValue(c.Fila.Reg, out var lista) ? lista : [],
                Registrado = registrado,
            };
        }).ToList();

        return new LecturaContratos(filas, ultimosRecibos);
    }

    // ── aplicar ─────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<DescuentoAplicacion>> AplicarAsync(
        int empresaId, int mes, int anno, IReadOnlyList<DescuentoSolicitud> solicitudes, string usuario,
        CancellationToken ct = default)
    {
        var resultado = new List<DescuentoAplicacion>();
        if (solicitudes.Count == 0) return resultado;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await EsquemaDescuentos.AsegurarAsync(conn, ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);

        try
        {
            foreach (var s in solicitudes.OrderBy(s => s.Reg))
            {
                await TomarCandadoAsync(conn, tx, $"descuento:{empresaId}:{s.Reg}", ct);

                var lectura = await LeerContratosAsync(conn, tx, empresaId, mes, anno, s.Reg, bloquear: true, ct);
                var contrato = lectura.Contratos.FirstOrDefault()
                    ?? throw new InvalidOperationException(
                        $"El contrato {s.Reg} no empieza a mitad de {mes:00}/{anno}; vuelva a calcular.");
                var recibos = lectura.UltimosRecibos;
                var tienda = contrato.Tienda;

                if (contrato.Registrado is { Aplicado: true })
                    throw new InvalidOperationException($"La tienda {tienda} ya tiene el descuento aplicado.");

                var mantenimiento = DescuentoInicioContrato.MantenimientoDelMes(contrato.Cuotas, contrato.FechaInicio);
                var error = DescuentoInicioContrato.Validar(s.Descuento, mantenimiento);
                if (error is not null)
                    throw new InvalidOperationException($"Tienda {tienda}: {error}");

                var destino = DescuentoInicioContrato.Destino(contrato.Cuotas, contrato.FechaInicio, s.Descuento)
                    ?? throw new InvalidOperationException(
                        $"Tienda {tienda}: el mantenimiento de {mes:00}/{anno} ya está cobrado y no hay otra cuota de " +
                        "mantenimiento pendiente que cubra el descuento. Genere el mantenimiento del mes siguiente " +
                        "y vuelva a intentarlo.");

                var saldada = DescuentoInicioContrato.QuedaSaldada(destino, s.Descuento);
                string? reciboCierre = null;
                if (saldada && !recibos.TryGetValue(destino.CuotaId, out reciboCierre))
                    throw new InvalidOperationException($"Tienda {tienda}: el descuento no puede dejar en cero una cuota sin pagos.");

                await RebajarCuotaAsync(conn, tx, empresaId, destino, s.Descuento, reciboCierre, ct);
                await AjustarSaldoAsync(conn, tx, empresaId, tienda, contrato.Reg, -s.Descuento, ct);

                var descuentoId = await GuardarCabeceraAsync(conn, tx, empresaId, contrato, mes, anno,
                    s.Descuento, mantenimiento, usuario, ct);

                await InsertarDetalleAsync(conn, tx, empresaId, descuentoId, destino, s.Descuento,
                    reciboCierre, usuario, ct);

                resultado.Add(new DescuentoAplicacion(
                    DescuentoId:  descuentoId,
                    Tienda:       tienda,
                    Reg:          contrato.Reg,
                    Descuento:    s.Descuento,
                    CuotaId:      destino.CuotaId,
                    Mes:          destino.Mes,
                    Anno:         destino.Anno,
                    MontoAntes:   destino.Monto,
                    MontoNuevo:   destino.Monto - s.Descuento,
                    CuotaSaldada: saldada));
            }

            await tx.CommitAsync(ct);
            return resultado;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private static async Task RebajarCuotaAsync(
        SqlConnection conn, SqlTransaction tx, int empresaId, CuotaDescontable cuota, decimal descuento,
        string? reciboCierre, CancellationToken ct)
    {
        // El importe esperado protege de que otra operación haya tocado la cuota entre la
        // lectura y la escritura (la lectura ya la dejó bloqueada, esto es la segunda llave).
        const string sql = """
            UPDATE dbo.Movimiento
            SET MontoS = MontoS - @Descuento,
                Estado = CASE WHEN @ReciboCierre IS NULL THEN Estado ELSE 1 END,
                Recibo = CASE WHEN @ReciboCierre IS NULL THEN Recibo ELSE @ReciboCierre END,
                FechaMod = GETDATE(),
                FechaModificacion = GETDATE()
            WHERE MovimientoId = @CuotaId
              AND EmpresaId = @EmpresaId
              AND ISNULL(Estado, 0) = 0
              AND Recibo IS NULL
              AND MontoS = @MontoEsperado;
            """;

        await using var cmd = new SqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("@Descuento", descuento);
        cmd.Parameters.AddWithValue("@ReciboCierre", (object?)reciboCierre ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@CuotaId", cuota.CuotaId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@MontoEsperado", cuota.Monto);
        if (await cmd.ExecuteNonQueryAsync(ct) != 1)
            throw new InvalidOperationException(
                "La cuota de mantenimiento cambió mientras se aplicaba el descuento. Vuelva a calcular.");
    }

    /// <summary>
    /// Mueve el saldo de mantenimiento del contrato, con el mismo criterio que la generación
    /// de la deuda (tienda y contrato).
    /// </summary>
    internal static async Task AjustarSaldoAsync(
        SqlConnection conn, SqlTransaction tx, int empresaId, string tienda, int reg, decimal importe,
        CancellationToken ct)
    {
        const string sql = """
            UPDATE dbo.SituacionActual
            SET SaldoSoles = ISNULL(SaldoSoles, 0) + @Importe
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(Tienda)) = @Tienda
              AND Reg = @Reg;
            """;

        await using var cmd = new SqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("@Importe", importe);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Tienda", tienda.Trim());
        cmd.Parameters.AddWithValue("@Reg", reg);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<int> GuardarCabeceraAsync(
        SqlConnection conn, SqlTransaction tx, int empresaId, DescuentoProRataFila contrato, int mes, int anno,
        decimal descuento, decimal mantenimiento, string usuario, CancellationToken ct)
    {
        const string sql = """
            DECLARE @Id int = (SELECT TOP 1 DescuentoId FROM dbo.Descuento WITH (UPDLOCK, HOLDLOCK)
                               WHERE EmpresaId = @EmpresaId AND Reg = @Reg
                               ORDER BY DescuentoId DESC);

            IF @Id IS NULL
            BEGIN
                INSERT INTO dbo.Descuento
                    (EmpresaId, Tienda, Reg, Inquilino, FechaInicio, DescuentoMant, DescuentoArb,
                     PagoMensual, TotalMensual, Activo, Aplicado, Mes, Anno, FechaAplicacion, Usuario, FechaCreacion)
                VALUES
                    (@EmpresaId, @Tienda, @Reg, @Inquilino, @FechaInicio, @Descuento, 0,
                     @Mantenimiento, @Mantenimiento - @Descuento, 1, 1, @Mes, @Anno, SYSUTCDATETIME(), @Usuario, GETDATE());
                SET @Id = CAST(SCOPE_IDENTITY() AS int);
            END
            ELSE
                UPDATE dbo.Descuento
                SET Tienda = @Tienda, Inquilino = @Inquilino, FechaInicio = @FechaInicio,
                    DescuentoMant = @Descuento, DescuentoArb = 0,
                    PagoMensual = @Mantenimiento, TotalMensual = @Mantenimiento - @Descuento,
                    Activo = 1, Aplicado = 1, Mes = @Mes, Anno = @Anno,
                    FechaAplicacion = SYSUTCDATETIME(), Usuario = @Usuario,
                    FechaModificacion = GETDATE()
                WHERE DescuentoId = @Id;

            SELECT @Id;
            """;

        await using var cmd = new SqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Reg", contrato.Reg);
        cmd.Parameters.AddWithValue("@Tienda", Recortar(contrato.Tienda, LargoTienda));
        cmd.Parameters.AddWithValue("@Inquilino", (object?)RecortarONulo(contrato.Inquilino, LargoInquilino) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@FechaInicio", contrato.FechaInicio.Date);
        cmd.Parameters.AddWithValue("@Descuento", descuento);
        cmd.Parameters.AddWithValue("@Mantenimiento", mantenimiento);
        cmd.Parameters.AddWithValue("@Mes", mes);
        cmd.Parameters.AddWithValue("@Anno", anno);
        cmd.Parameters.AddWithValue("@Usuario", Recortar(usuario, LargoUsuario));
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    private static async Task InsertarDetalleAsync(
        SqlConnection conn, SqlTransaction tx, int empresaId, int descuentoId, CuotaDescontable cuota,
        decimal descuento, string? reciboCierre, string usuario, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO dbo.DescuentoCuota
                (DescuentoId, EmpresaId, CuotaId, Mes, Anno, MontoAntes, Descuento, CerroCuota, ReciboCierre,
                 Usuario, FechaRegistro)
            VALUES
                (@DescuentoId, @EmpresaId, @CuotaId, @Mes, @Anno, @MontoAntes, @Descuento, @CerroCuota, @ReciboCierre,
                 @Usuario, SYSUTCDATETIME());
            """;

        await using var cmd = new SqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("@DescuentoId", descuentoId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@CuotaId", cuota.CuotaId);
        cmd.Parameters.AddWithValue("@Mes", cuota.Mes);
        cmd.Parameters.AddWithValue("@Anno", cuota.Anno);
        cmd.Parameters.AddWithValue("@MontoAntes", cuota.Monto);
        cmd.Parameters.AddWithValue("@Descuento", descuento);
        cmd.Parameters.AddWithValue("@CerroCuota", reciboCierre is not null);
        cmd.Parameters.AddWithValue("@ReciboCierre", (object?)reciboCierre ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Usuario", Recortar(usuario, LargoUsuario));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    // ── quitar ──────────────────────────────────────────────────────────────

    public async Task<DescuentoQuitado?> QuitarAsync(
        int empresaId, int descuentoId, string usuario, CancellationToken ct = default)
    {
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await EsquemaDescuentos.AsegurarAsync(conn, ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);

        try
        {
            const string cabeceraSql = """
                SELECT Reg, LTRIM(RTRIM(Tienda)), Aplicado
                FROM dbo.Descuento WITH (UPDLOCK, ROWLOCK)
                WHERE DescuentoId = @Id AND EmpresaId = @EmpresaId;
                """;

            int reg;
            string tienda;
            bool aplicado;
            await using (var cmd = new SqlCommand(cabeceraSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@Id", descuentoId);
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct))
                {
                    await r.CloseAsync();
                    await tx.RollbackAsync(ct);
                    return null;
                }
                if (r.IsDBNull(0))
                    throw new InvalidOperationException("El descuento no está asociado a un contrato.");
                reg = r.GetInt32(0);
                tienda = r.GetString(1);
                aplicado = r.GetBoolean(2);
            }

            if (!aplicado)
                throw new InvalidOperationException($"El descuento de la tienda {tienda} no está aplicado.");

            await TomarCandadoAsync(conn, tx, $"descuento:{empresaId}:{reg}", ct);

            const string detalleSql = """
                SELECT dc.DescuentoCuotaId, dc.CuotaId, dc.Descuento, dc.CerroCuota, dc.ReciboCierre,
                       dc.Mes, dc.Anno,
                       m.MovimientoId, ISNULL(m.MontoS, 0), ISNULL(m.Estado, 0),
                       NULLIF(LTRIM(RTRIM(m.Recibo)), ''),
                       ISNULL((SELECT SUM(pc.Monto) FROM dbo.PagoCuota pc
                               WHERE pc.EmpresaId = m.EmpresaId AND pc.CuotaId = m.MovimientoId
                                 AND pc.Anulado = 0), 0),
                       LTRIM(RTRIM(m.Codigo)), m.Reg
                FROM dbo.DescuentoCuota dc WITH (UPDLOCK, ROWLOCK)
                LEFT JOIN dbo.Movimiento m WITH (UPDLOCK, ROWLOCK)
                  ON m.MovimientoId = dc.CuotaId AND m.EmpresaId = dc.EmpresaId
                WHERE dc.DescuentoId = @Id AND dc.EmpresaId = @EmpresaId AND dc.Anulado = 0;
                """;

            var filas = new List<(int DetalleId, int CuotaId, decimal Descuento, bool CerroCuota, string? ReciboCierre,
                                  int? Mes, int? Anno, bool Existe, decimal Monto, bool Cancelada, string? Recibo,
                                  decimal Pagado, string? Codigo, int? RegCuota)>();
            await using (var cmd = new SqlCommand(detalleSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@Id", descuentoId);
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                {
                    filas.Add((
                        r.GetInt32(0), r.GetInt32(1), r.GetDecimal(2), r.GetBoolean(3),
                        r.IsDBNull(4) ? null : r.GetString(4).Trim(),
                        r.IsDBNull(5) ? null : Convert.ToInt32(r.GetValue(5)),
                        r.IsDBNull(6) ? null : Convert.ToInt32(r.GetValue(6)),
                        !r.IsDBNull(7),
                        r.GetDecimal(8),
                        Convert.ToBoolean(r.GetValue(9)),
                        r.IsDBNull(10) ? null : r.GetString(10),
                        r.GetDecimal(11),
                        r.IsDBNull(12) ? null : r.GetString(12),
                        r.IsDBNull(13) ? null : r.GetInt32(13)));
                }
            }

            decimal restituido = 0m;
            foreach (var f in filas)
            {
                if (!f.Existe) continue;

                var cerrada = f.Cancelada || f.Recibo is not null;
                var reabrir = false;
                if (cerrada)
                {
                    // Solo se reabre si la cerró el propio descuento y nadie la tocó después.
                    var laCerroElDescuento = f.CerroCuota
                        && string.Equals(f.Recibo, f.ReciboCierre, StringComparison.OrdinalIgnoreCase)
                        && Math.Abs(f.Monto - f.Pagado) <= DescuentoInicioContrato.Tolerancia;
                    if (!laCerroElDescuento)
                        throw new InvalidOperationException(
                            $"El mantenimiento {f.Mes:00}/{f.Anno} de la tienda {tienda} ya se cobró con el descuento " +
                            $"(recibo {f.Recibo}). Para quitarlo, primero anule ese recibo.");
                    reabrir = true;
                }

                const string restituirSql = """
                    UPDATE dbo.Movimiento
                    SET MontoS = MontoS + @Descuento,
                        Estado = CASE WHEN @Reabrir = 1 THEN 0 ELSE Estado END,
                        Recibo = CASE WHEN @Reabrir = 1 THEN NULL ELSE Recibo END,
                        FechaMod = GETDATE(),
                        FechaModificacion = GETDATE()
                    WHERE MovimientoId = @CuotaId AND EmpresaId = @EmpresaId;
                    """;
                await using (var cmd = new SqlCommand(restituirSql, conn, tx))
                {
                    cmd.Parameters.AddWithValue("@Descuento", f.Descuento);
                    cmd.Parameters.AddWithValue("@Reabrir", reabrir);
                    cmd.Parameters.AddWithValue("@CuotaId", f.CuotaId);
                    cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                    await cmd.ExecuteNonQueryAsync(ct);
                }

                await AjustarSaldoAsync(conn, tx, empresaId, f.Codigo ?? tienda, f.RegCuota ?? reg, f.Descuento, ct);
                restituido += f.Descuento;
            }

            const string cerrarSql = """
                UPDATE dbo.DescuentoCuota
                SET Anulado = 1, FechaAnu = SYSUTCDATETIME(), UsuarioAnu = @Usuario
                WHERE DescuentoId = @Id AND EmpresaId = @EmpresaId AND Anulado = 0;

                UPDATE dbo.Descuento
                SET Aplicado = 0, Activo = 0, FechaModificacion = GETDATE()
                WHERE DescuentoId = @Id AND EmpresaId = @EmpresaId;
                """;
            await using (var cmd = new SqlCommand(cerrarSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@Usuario", Recortar(usuario, LargoUsuario));
                cmd.Parameters.AddWithValue("@Id", descuentoId);
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                await cmd.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);
            return new DescuentoQuitado(descuentoId, tienda, reg, restituido, filas.Count(f => f.Existe));
        }
        catch
        {
            if (tx.Connection is not null)
                await tx.RollbackAsync(ct);
            throw;
        }
    }

    // ── utilidades ──────────────────────────────────────────────────────────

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
                "Otra persona está modificando este descuento en este momento. Inténtelo de nuevo en unos segundos.");
    }

    private static string Recortar(string valor, int largo)
    {
        var limpio = valor.Trim();
        return limpio.Length <= largo ? limpio : limpio[..largo];
    }

    private static string? RecortarONulo(string? valor, int largo)
        => string.IsNullOrWhiteSpace(valor) ? null : Recortar(valor, largo);
}
