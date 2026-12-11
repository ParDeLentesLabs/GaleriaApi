using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class CobranzaRepository : BaseRepository, ICobranzaRepository
{
    private readonly IConfiguration _configuration;

    public CobranzaRepository(IConfiguration configuration) : base(configuration)
    {
        _configuration = configuration;
    }

    // ── Pagos parciales de cuotas ────────────────────────────────────────────
    // dbo.PagoCuota guarda cuánto de cada cuota cubrió cada recibo. Saldo de la cuota =
    // Monto − SUM(PagoCuota.Monto no anulado); la cuota solo se cancela cuando llega a 0.
    // Se crea al vuelo (igual que la tabla de métricas) para no depender de correr la
    // migración 019 a mano en cada entorno.
    private const string SqlCrearPagoCuota = """
        CREATE TABLE dbo.PagoCuota (
            PagoCuotaId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PagoCuota PRIMARY KEY,
            EmpresaId   int            NOT NULL,
            CuotaId     int            NOT NULL,
            ReciboId    int            NOT NULL,
            Recibo      nvarchar(20)   NULL,
            Monto       decimal(18,2)  NOT NULL,
            Moneda      nvarchar(10)   NOT NULL CONSTRAINT DF_PagoCuota_Moneda DEFAULT 'SOLES',
            Fecha       datetime       NOT NULL CONSTRAINT DF_PagoCuota_Fecha  DEFAULT GETDATE(),
            Usuario     nvarchar(100)  NULL,
            Anulado     bit            NOT NULL CONSTRAINT DF_PagoCuota_Anulado DEFAULT 0,
            FechaAnu    datetime       NULL
        );
        CREATE INDEX IX_PagoCuota_Cuota  ON dbo.PagoCuota (EmpresaId, CuotaId, Anulado);
        CREATE INDEX IX_PagoCuota_Recibo ON dbo.PagoCuota (EmpresaId, ReciboId);
        """;

    // Backfill: las cuotas ya canceladas antes de existir el detalle quedan con su pago
    // completo registrado, para que el saldo por cuota y el historial del cliente cuadren.
    private const string SqlBackfillPagoCuota = """
        INSERT INTO dbo.PagoCuota (EmpresaId, CuotaId, ReciboId, Recibo, Monto, Moneda, Fecha, Usuario, Anulado)
        SELECT c.EmpresaId, c.MovimientoId, r.MovimientoId, c.Recibo,
               CASE WHEN UPPER(ISNULL(c.Moneda,'SOLES')) = 'SOLES'
                    THEN ISNULL(c.MontoS, ISNULL(c.MontoD, 0))
                    ELSE ISNULL(NULLIF(c.MontoD, 0), ISNULL(c.MontoS, 0)) END,
               UPPER(ISNULL(c.Moneda,'SOLES')), ISNULL(r.Fecha, c.Fecha), r.Usuario, 0
        FROM dbo.Movimiento c
        JOIN dbo.Movimiento r
          ON r.EmpresaId = c.EmpresaId
         AND LTRIM(RTRIM(r.Recibo)) = LTRIM(RTRIM(c.Recibo))
         AND r.Serie IS NOT NULL
        WHERE c.Serie IS NULL AND c.Mes IS NOT NULL AND c.Recibo IS NOT NULL
          AND ISNULL(c.Estado, 0) = 1
          AND NOT EXISTS (SELECT 1 FROM dbo.PagoCuota pc
                          WHERE pc.EmpresaId = c.EmpresaId AND pc.CuotaId = c.MovimientoId);
        """;

    /// <summary>Monto de una cuota expresado en su propia moneda (SQL reutilizable).</summary>
    private const string SqlMontoCuota = """
        CASE WHEN UPPER(ISNULL({0}.Moneda,'SOLES')) = 'SOLES'
             THEN ISNULL({0}.MontoS, ISNULL({0}.MontoD, 0))
             ELSE ISNULL(NULLIF({0}.MontoD, 0), ISNULL({0}.MontoS, 0)) END
        """;

    /// <summary>
    /// Crea dbo.PagoCuota la primera vez que se necesita (migración 019) y rellena los pagos
    /// de las cuotas ya canceladas. El CREATE va en su propio lote: dejarlo dentro de un
    /// IF junto a sentencias que usan la tabla hace que SQL Server falle con
    /// "There is already an object named 'PagoCuota'" en la siguiente llamada.
    /// </summary>
    private static async Task AsegurarPagoCuotaAsync(
        SqlConnection connection, SqlTransaction? transaction, CancellationToken cancellationToken)
    {
        const string existeSql = "SELECT CASE WHEN OBJECT_ID('dbo.PagoCuota', 'U') IS NULL THEN 0 ELSE 1 END;";
        await using (var existeCmd = new SqlCommand(existeSql, connection, transaction))
        {
            var existe = Convert.ToInt32(await existeCmd.ExecuteScalarAsync(cancellationToken)) == 1;
            if (existe) return;
        }

        await using (var crearCmd = new SqlCommand(SqlCrearPagoCuota, connection, transaction))
            await crearCmd.ExecuteNonQueryAsync(cancellationToken);

        await using (var backfillCmd = new SqlCommand(SqlBackfillPagoCuota, connection, transaction))
            await backfillCmd.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Cobro protegido contra el doble envío (M-01 del CODIGO 123): con la misma clave de pedido (la pantalla la crea al
    /// abrir el cobro y la repite si reintenta), el segundo envío no graba otro recibo y devuelve el primero. Doble clic,
    /// red lenta o «reintentar» ya no sacan dos recibos por un solo pago.
    /// </summary>
    public async Task<(int MovimientoId, string Recibo, string Moneda, string? Afiliado)> RegistrarPagoAsync(
        int empresaId,
        string tienda,
        int reg,
        string grupo,
        decimal monto,
        string moneda,
        decimal tipoCambio,
        decimal montoSoles,
        int? tipoCambioDiaId,
        string? obs,
        string? dni,
        string? afiliado,
        string? piso,
        DateTime? fInicio,
        DateTime? fFinal,
        DateTime? fechaMod,
        string usuario,
        DateTime fecha,
        bool aceptarSinSaldo,
        IReadOnlyList<int>? deudaIds = null,
        IReadOnlyList<PagoCuotaAsignacion>? asignaciones = null,
        CancellationToken cancellationToken = default,
        string? clavePedido = null,
        string? nota = null)
    {
        var clave = string.IsNullOrWhiteSpace(clavePedido) ? null : clavePedido.Trim();
        nota = string.IsNullOrWhiteSpace(nota) ? null : nota.Trim();
        if (nota is { Length: > 300 }) nota = nota[..300];
        if (clave is not null && await CobroPorClaveAsync(empresaId, clave, cancellationToken) is { } previo)
            return previo;

        try
        {
            return await RegistrarPagoUnaVezAsync(
                empresaId, tienda, reg, grupo, monto, moneda, tipoCambio, montoSoles, tipoCambioDiaId, obs, dni, afiliado, piso,
                fInicio, fFinal, fechaMod, usuario, fecha, aceptarSinSaldo, deudaIds, asignaciones, clave, nota, cancellationToken);
        }
        catch (SqlException ex) when (clave is not null && ex.Number is 2627 or 2601)
        {
            // Los dos envíos llegaron a la vez: el otro grabó primero y este se deshizo entero.
            if (await CobroPorClaveAsync(empresaId, clave, cancellationToken) is { } ganador)
                return ganador;
            throw;
        }
    }

    private async Task<(int MovimientoId, string Recibo, string Moneda, string? Afiliado)?> CobroPorClaveAsync(
        int empresaId, string clave, CancellationToken ct)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(ct);
        await using var cmd = new SqlCommand("""
            SELECT k.MovimientoId, k.Recibo, ISNULL(m.Moneda, ''), m.Afiliado
            FROM dbo.CobroClave k
            JOIN dbo.Movimiento m ON m.MovimientoId = k.MovimientoId AND m.EmpresaId = k.EmpresaId
            WHERE k.EmpresaId = @EmpresaId AND k.Clave = @Clave;
            """, connection);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Clave", clave);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return (r.GetInt32(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3));
    }

    private async Task<(int MovimientoId, string Recibo, string Moneda, string? Afiliado)> RegistrarPagoUnaVezAsync(
        int empresaId,
        string tienda,
        int reg,
        string grupo,
        decimal monto,
        string moneda,
        decimal tipoCambio,
        decimal montoSoles,
        int? tipoCambioDiaId,
        string? obs,
        string? dni,
        string? afiliado,
        string? piso,
        DateTime? fInicio,
        DateTime? fFinal,
        DateTime? fechaMod,
        string usuario,
        DateTime fecha,
        bool aceptarSinSaldo,
        IReadOnlyList<int>? deudaIds,
        IReadOnlyList<PagoCuotaAsignacion>? asignaciones,
        string? clave,
        string? nota,
        CancellationToken cancellationToken)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var transaction = connection.BeginTransaction();

        try
        {
            // 1. Número de recibo correlativo para cobros: se toma más abajo, después de comprobar el contrato (paso 2), para que un
            //    cobro rechazado no use la numeración (leer el último número bloquea los cobros de toda la galería).
            bool esAlquiler = grupo.StartsWith("ALQ", StringComparison.OrdinalIgnoreCase);
            var prefix = esAlquiler ? "CO" : "CM";

            // 2. Datos del contrato desde Padron (RUC, Rep. Legal, Moneda, Nombre, DNI).
            //    Con Reg, el de ese Reg (no se mezclan contratos de la misma tienda); sin Reg, el vigente de la tienda.
            string? ruc = null;
            string? rl = null;
            string? monedaContrato = null;
            string? nombreContrato = null;
            string? dniContrato = null;
            string? pisoContrato = null;
            var hayContrato = false;
            // El nombre del recibo es el del inquilino (quien paga); Padron.Nombre suele traer
            // el nombre del local ("LOCAL 1101"), así que se prioriza el del cliente.
            const string padronSql = """
                SELECT TOP 1 pa.RUC, pa.RepresentanteLegal, pa.Moneda,
                       ISNULL(NULLIF(LTRIM(RTRIM(i.Nombre)), ''), pa.Nombre) AS Nombre,
                       ISNULL(NULLIF(LTRIM(RTRIM(pa.DNI)), ''), i.Dni)       AS DNI,
                       COALESCE(NULLIF(LTRIM(RTRIM(pa.PisoTexto)), ''),
                                NULLIF(LTRIM(RTRIM(pi.Nombre)), ''),
                                CAST(pi.Numero AS NVARCHAR(50)))              AS Piso
                FROM dbo.PadronActivo pa
                LEFT JOIN dbo.Inquilino i ON i.InquilinoId = pa.InquilinoId
                LEFT JOIN dbo.Piso pi ON pi.PisoId = pa.PisoId
                WHERE pa.EmpresaId = @EmpresaId
                  AND LTRIM(RTRIM(pa.Puesto)) = @Tienda
                  AND ISNULL(pa.Activo,'') <> 'N'
                  AND (@Reg IS NULL OR pa.Reg = @Reg)
                ORDER BY CASE WHEN @Reg IS NOT NULL AND pa.Reg = @Reg THEN 0 ELSE 1 END,
                         -- Sin Reg, el vigente: el firmado a futuro (FUTURO) tiene un Reg mayor pero aún no empieza.
                         CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(pa.Situacion, '')))) = 'FUTURO' THEN 1 ELSE 0 END, pa.Reg DESC;
                """;
            await using (var padronCmd = new SqlCommand(padronSql, connection, transaction))
            {
                padronCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                padronCmd.Parameters.AddWithValue("@Tienda", tienda);
                padronCmd.Parameters.AddWithValue("@Reg", reg > 0 ? (object)reg : DBNull.Value);
                await using var pr = await padronCmd.ExecuteReaderAsync(cancellationToken);
                if (await pr.ReadAsync(cancellationToken))
                {
                    hayContrato    = true;
                    ruc            = pr.IsDBNull(0) ? null : pr.GetString(0);
                    rl             = pr.IsDBNull(1) ? null : pr.GetString(1);
                    monedaContrato = pr.IsDBNull(2) ? null : pr.GetString(2);
                    nombreContrato = pr.IsDBNull(3) ? null : pr.GetString(3);
                    dniContrato    = pr.IsDBNull(4) ? null : pr.GetString(4);
                    pisoContrato   = pr.IsDBNull(5) ? null : pr.GetString(5);
                }
            }

            // El cobro es de un contrato que existe: de esa tienda y, con Reg, de ese Reg (B-56). Antes, sin fila (tienda inexistente, Reg de
            // otra tienda o que no existe, contrato anulado) seguía igual y dejaba un recibo válido sin contrato, que entraba a la caja y al
            // tablero. Va antes de tomar el número de recibo: un cobro rechazado no usa la numeración.
            if (ReglasCobro.MotivoSinContrato(hayContrato, tienda, reg) is { } motivoSinContrato)
                throw new InvalidOperationException(motivoSinContrato);

            var recibo = await GenerarReciboAsync(connection, transaction, empresaId, prefix, cancellationToken);

            // Regla de negocio (quien paga es el cliente; nosotros registramos):
            //  - ALQUILER se cobra en la moneda del contrato; MANTENIMIENTO siempre en soles.
            //    Lo que envíe el cliente HTTP no puede cambiar la moneda del contrato.
            //  - El nombre del recibo es el del inquilino registrado en el padrón.
            var monedaPedida = NormalizarMoneda(moneda);
            moneda = esAlquiler
                ? NormalizarMoneda(string.IsNullOrWhiteSpace(monedaContrato) ? moneda : monedaContrato)
                : "SOLES";

            // El tipo de cambio del día se cargó según la moneda del pedido: si el contrato es de la otra, el recibo quedaba
            // sin tipo de cambio (o con uno que sobra) y la Situación Actual descontaba montos sin convertir (B-45).
            if (Monedas.EsDolares(monedaPedida) != Monedas.EsDolares(moneda))
                throw new InvalidOperationException(
                    $"{(esAlquiler ? "El contrato" : "El mantenimiento")} se cobra en {(Monedas.EsDolares(moneda) ? "dólares" : "soles")}: " +
                    "elija esa moneda en el cobro y vuelva a grabarlo.");
            if (!string.IsNullOrWhiteSpace(nombreContrato)) afiliado = nombreContrato.Trim();
            if (string.IsNullOrWhiteSpace(dni) && !string.IsNullOrWhiteSpace(dniContrato)) dni = dniContrato.Trim();
            // El piso es del local, no de quien cobra: se toma del padron y lo que mande el
            // cliente HTTP queda solo de respaldo. Sin esto ningun recibo lo tenia grabado.
            if (!string.IsNullOrWhiteSpace(pisoContrato)) piso = pisoContrato.Trim();
            // Movimiento.Piso es nvarchar(10): un piso más largo hacía fallar el cobro entero.
            if (piso is { Length: > 10 }) piso = piso[..10];

            // 3. No se cobra más de lo que se debe (FoxPro: «El monto ingresado es mayor al
            //    SALDO»). Antes el exceso solo quedaba marcado «Neg» y la pantalla traía la
            //    casilla de verificación ya marcada, así que se podía cobrar dos veces lo mismo.
            //    Con el saldo en cero solo pasa un adelanto aceptado a propósito.
            await AsegurarPagoCuotaAsync(connection, transaction, cancellationToken);

            var deuda = await ObtenerDeudaContratoAsync(
                connection, transaction, empresaId, tienda, reg, grupo, esAlquiler,
                Monedas.EsDolares(moneda), cancellationToken);
            var neg = ReglasCobro.EvaluarExceso(
                monto, deuda, aceptarSinSaldo, Monedas.EsDolares(moneda) ? "US$" : "S/");

            // 4. Determinar montos por campo
            bool esDolares = Monedas.EsDolares(moneda);
            bool esSoles = !esDolares;
            decimal? montoD = esDolares ? monto : null;
            decimal? montoS = esSoles ? monto : null;
            decimal? soles = esDolares && tipoCambio > 0 ? montoSoles : null;
            decimal? tc = tipoCambio > 0 ? tipoCambio : null;
            string ccodigo = esAlquiler ? "E001" : "E006";
            // Serie = parte antes del guión en el recibo (ej. "CO" de "CO-00001")
            var serie = recibo.Contains('-') ? recibo[..recibo.IndexOf('-')] : prefix;

            // 5. INSERT en Movimiento con todos los campos del sistema legacy
            const string insertSql = """
                INSERT INTO dbo.Movimiento
                    (EmpresaId, Recibo, Fecha, Op, DNI, Afiliado, Concepto, Codigo, Obs,
                     MontoS, MontoD, TC, T_C, Soles, Moneda, Grupo, Reg, Piso,
                     FInicio, FFinal, FechaMod, Usuario,
                     RUC, RL, CCodigo, Serie, Neg, TipoCambioDiaId,
                     Nota, SaldoQueda,
                     Estado, FechaCreacion)
                VALUES
                    (@EmpresaId, @Recibo, @Fecha, 'I', @DNI, @Afiliado, @Concepto, @Codigo, @Obs,
                     @MontoS, @MontoD, @TC, @TC, @Soles, @Moneda, @Grupo, @Reg, @Piso,
                     @FInicio, @FFinal, @FechaMod, @Usuario,
                     @RUC, @RL, @CCodigo, @Serie, @Neg, @TipoCambioDiaId,
                     @Nota, @SaldoQueda,
                     1, GETDATE());
                SELECT CAST(SCOPE_IDENTITY() AS int);
                """;

            await using var insertCmd = new SqlCommand(insertSql, connection, transaction);
            insertCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            insertCmd.Parameters.AddWithValue("@Recibo", recibo);
            insertCmd.Parameters.Add("@Fecha", System.Data.SqlDbType.Date).Value = fecha.Date;
            insertCmd.Parameters.AddWithValue("@DNI", (object?)dni ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@Afiliado", (object?)afiliado ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@Concepto", esAlquiler ? "ALQUILER" : "MANTENIMIENTO");
            insertCmd.Parameters.AddWithValue("@Codigo", tienda);
            insertCmd.Parameters.AddWithValue("@Obs", (object?)obs ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@MontoS", (object?)montoS ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@MontoD", (object?)montoD ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@TC", (object?)tc ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@Soles", (object?)soles ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@TipoCambioDiaId", (object?)tipoCambioDiaId ?? DBNull.Value);
            // Normalizar a mayúsculas: el frontend/reportes comparan contra 'SOLES'/'DOLARES'
            insertCmd.Parameters.AddWithValue("@Moneda", moneda.Trim().ToUpperInvariant());
            insertCmd.Parameters.AddWithValue("@Grupo", grupo.ToUpperInvariant());
            insertCmd.Parameters.AddWithValue("@Reg", reg > 0 ? (object)reg : DBNull.Value);
            insertCmd.Parameters.AddWithValue("@Piso", (object?)piso ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@FInicio", (object?)fInicio ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@FFinal", (object?)fFinal ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@FechaMod", (object?)fechaMod ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@Usuario", usuario);
            insertCmd.Parameters.AddWithValue("@RUC", (object?)ruc ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@RL", (object?)rl ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@CCodigo", ccodigo);
            insertCmd.Parameters.AddWithValue("@Serie", serie);
            insertCmd.Parameters.AddWithValue("@Neg", (object?)neg ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@Nota", (object?)nota ?? DBNull.Value);
            // P-03: lo que queda debiendo el contrato en este concepto después del cobro (FoxPro: CANCELADO si llega a 0).
            insertCmd.Parameters.AddWithValue("@SaldoQueda", Math.Round(deuda - monto, 2));

            var movimientoId = (int)(await insertCmd.ExecuteScalarAsync(cancellationToken))!;

            // 6. Aplicar el importe cobrado a las cuotas (admite pago parcial).
            //    Cada aplicación queda en dbo.PagoCuota; la cuota solo se marca como
            //    cancelada (Estado = 1 + Recibo) cuando su saldo llega a cero, de modo que
            //    una cuota pagada a medias sigue apareciendo en Cobranzas con su saldo.
            //    Debe ir ANTES de actualizar SituacionActual/Padron: la evaluación de
            //    CANCELADO busca cuotas con Recibo IS NULL; si se marcaran después, el
            //    contrato quedaría PENDIENTE aunque se haya pagado todo (contratos en soles
            //    no tienen el fallback por TotalDolares).
            await AsegurarPagoCuotaAsync(connection, transaction, cancellationToken);

            var aplicaciones = await ResolverAplicacionesAsync(
                connection, transaction, empresaId, tienda, reg, grupo, monto,
                deudaIds, asignaciones, aceptarSobrante: aceptarSinSaldo, cancellationToken);

            foreach (var (cuotaId, montoAplicado, saldoQueda) in aplicaciones)
            {
                // El pago de la cuota lleva la fecha del recibo con la hora de Lima: así el
                // historial de la cuota y el recibo dicen el mismo día.
                var insertPagoCuotaSql = $"""
                    INSERT INTO dbo.PagoCuota
                        (EmpresaId, CuotaId, ReciboId, Recibo, Monto, Moneda, Fecha, Usuario, Anulado)
                    VALUES
                        (@EmpresaId, @CuotaId, @ReciboId, @Recibo, @Monto, @Moneda,
                         DATEADD(day, DATEDIFF(day, 0, @Fecha), CAST(CAST({HoraPeru.SqlAhora} AS time) AS datetime)),
                         @Usuario, 0);
                    """;
                await using (var pcCmd = new SqlCommand(insertPagoCuotaSql, connection, transaction))
                {
                    pcCmd.Parameters.Add("@Fecha", System.Data.SqlDbType.Date).Value = fecha.Date;
                    pcCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                    pcCmd.Parameters.AddWithValue("@CuotaId", cuotaId);
                    pcCmd.Parameters.AddWithValue("@ReciboId", movimientoId);
                    pcCmd.Parameters.AddWithValue("@Recibo", recibo);
                    pcCmd.Parameters.AddWithValue("@Monto", montoAplicado);
                    pcCmd.Parameters.AddWithValue("@Moneda", moneda.Trim().ToUpperInvariant());
                    pcCmd.Parameters.AddWithValue("@Usuario", (object?)usuario ?? DBNull.Value);
                    await pcCmd.ExecuteNonQueryAsync(cancellationToken);
                }

                // Cuota totalmente cubierta → se cancela y deja de listarse como pendiente.
                if (saldoQueda <= ToleranciaMonto)
                {
                    const string cancelarCuotaSql = """
                        UPDATE dbo.Movimiento
                        SET Recibo = @Recibo, Estado = 1, FechaMod = GETDATE()
                        WHERE MovimientoId = @CuotaId AND EmpresaId = @EmpresaId;
                        """;
                    await using var cancelCmd = new SqlCommand(cancelarCuotaSql, connection, transaction);
                    cancelCmd.Parameters.AddWithValue("@Recibo", recibo);
                    cancelCmd.Parameters.AddWithValue("@CuotaId", cuotaId);
                    cancelCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                    await cancelCmd.ExecuteNonQueryAsync(cancellationToken);
                }
            }

            // 7. UPDATE SituacionActual + flags CANCELADO en Padron (con las cuotas ya marcadas)
            await ActualizarSituacionActualAsync(connection, transaction, empresaId, tienda, reg, grupo, monto, moneda, tipoCambio, montoSoles, cancellationToken);

            // 8. La clave del pedido, en la misma transacción: si otro envío con la misma clave ya grabó, esto choca con la
            //    llave primaria y el cobro entero se deshace (M-01).
            if (clave is not null)
            {
                await using var claveCmd = new SqlCommand(
                    "INSERT INTO dbo.CobroClave (EmpresaId, Clave, MovimientoId, Recibo) VALUES (@EmpresaId, @Clave, @MovimientoId, @Recibo);",
                    connection, transaction);
                claveCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                claveCmd.Parameters.AddWithValue("@Clave", clave);
                claveCmd.Parameters.AddWithValue("@MovimientoId", movimientoId);
                claveCmd.Parameters.AddWithValue("@Recibo", recibo);
                await claveCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return (movimientoId, recibo, moneda, afiliado);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    /// <summary>Tolerancia de redondeo al comparar importes (medio céntimo).</summary>
    private const decimal ToleranciaMonto = DistribucionPagoCuotas.Tolerancia;

    /// <summary>
    /// Lo que un contrato debe en un grupo (ALQUILER o MANTENIMIENTO), en la moneda del cobro:
    /// el «Saldo» de Cobranzas en FoxPro (cargos − pagos), armado con las fuentes de la web.
    /// <para>· Cuotas web pendientes, menos lo ya pagado a cuenta de cada una.</para>
    /// <para>· Cargos heredados de CtaCte sin cuota espejo, menos lo cobrado que no quedó
    /// aplicado a ninguna cuota (eso es lo que los amortiza).</para>
    /// <para>· En contratos de alquiler antiguos, sin cuotas, manda si es mayor el saldo de la
    /// Situación Actual de FoxPro: meses × mensual del padrón menos los recibos de alquiler del
    /// contrato. Antes se tomaba dbo.SituacionActual, que casi nunca se actualizaba y mezclaba el
    /// alquiler con el mantenimiento.</para>
    /// </summary>
    private static async Task<decimal> ObtenerDeudaContratoAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int empresaId,
        string tienda,
        int reg,
        string grupo,
        bool esAlquiler,
        bool esDolares,
        CancellationToken cancellationToken)
    {
        const string esDolaresCtaCte = "CASE WHEN UPPER(LTRIM(RTRIM(ISNULL({0}.Moneda,'{1}')))) IN ('DOLARES','ME','DOLAR','USD','US$') THEN 1 ELSE 0 END";

        var sql = $"""
            SELECT
                CASE WHEN EXISTS (
                        SELECT 1 FROM dbo.Movimiento c
                        WHERE c.EmpresaId = @EmpresaId
                          AND LTRIM(RTRIM(c.Codigo)) = @Tienda
                          AND (@Reg IS NULL OR c.Reg = @Reg)
                          AND UPPER(LTRIM(RTRIM(ISNULL(c.Grupo,'')))) = @Grupo
                          AND c.Op = 'I' AND c.Serie IS NULL AND c.Mes IS NOT NULL)
                     THEN 1 ELSE 0 END AS TieneCuotas,
                ISNULL((SELECT SUM({string.Format(SqlMontoCuota, "m")} - ISNULL(p.Pagado, 0))
                        FROM dbo.Movimiento m
                        OUTER APPLY (
                            SELECT SUM(pc.Monto) AS Pagado
                            FROM dbo.PagoCuota pc
                            WHERE pc.EmpresaId = m.EmpresaId AND pc.CuotaId = m.MovimientoId AND pc.Anulado = 0
                        ) p
                        WHERE m.EmpresaId = @EmpresaId
                          AND LTRIM(RTRIM(m.Codigo)) = @Tienda
                          AND (@Reg IS NULL OR m.Reg = @Reg)
                          AND UPPER(LTRIM(RTRIM(ISNULL(m.Grupo,'')))) = @Grupo
                          AND m.Op = 'I' AND m.Serie IS NULL AND m.Mes IS NOT NULL
                          AND m.Recibo IS NULL AND ISNULL(m.Estado, 0) = 0), 0) AS SaldoCuotas,
                ISNULL((SELECT SUM(ISNULL(cc.MontoD, 0))
                        FROM dbo.CtaCte cc
                        WHERE cc.EmpresaId = @EmpresaId
                          AND LTRIM(RTRIM(cc.Puesto)) = @Tienda
                          AND (@Reg IS NULL OR cc.Reg = @Reg)
                          AND UPPER(LTRIM(RTRIM(ISNULL(cc.Grupo,'')))) = @Grupo
                          AND {string.Format(esDolaresCtaCte, "cc", "MN")} = @EsDolares
                          AND NOT EXISTS (
                                SELECT 1 FROM dbo.Movimiento mc
                                WHERE mc.EmpresaId = cc.EmpresaId
                                  AND LTRIM(RTRIM(mc.Codigo)) = LTRIM(RTRIM(cc.Puesto))
                                  AND mc.Reg = cc.Reg
                                  AND mc.Op = 'I' AND mc.Serie IS NULL AND mc.Mes IS NOT NULL
                                  AND UPPER(LTRIM(RTRIM(ISNULL(mc.Grupo,'')))) = UPPER(LTRIM(RTRIM(ISNULL(cc.Grupo,''))))
                                  AND mc.Anno = cc.Anno
                                  AND TRY_CAST(mc.Mes AS int) = TRY_CAST(cc.Mes AS int))), 0) AS CargosCtaCte,
                ISNULL((SELECT SUM(CASE WHEN @EsDolares = 1 THEN ISNULL(r.MontoD, 0) ELSE ISNULL(r.MontoS, 0) END
                                   - ISNULL(a.Asignado, 0))
                        FROM dbo.Movimiento r
                        OUTER APPLY (
                            SELECT SUM(pc.Monto) AS Asignado
                            FROM dbo.PagoCuota pc
                            WHERE pc.EmpresaId = r.EmpresaId AND pc.ReciboId = r.MovimientoId AND pc.Anulado = 0
                        ) a
                        WHERE r.EmpresaId = @EmpresaId
                          AND LTRIM(RTRIM(r.Codigo)) = @Tienda
                          AND (@Reg IS NULL OR r.Reg = @Reg)
                          AND UPPER(LTRIM(RTRIM(ISNULL(r.Grupo,'')))) = @Grupo
                          AND r.Op = 'I' AND r.Serie IS NOT NULL AND ISNULL(r.Estado, 0) = 1
                          AND {string.Format(esDolaresCtaCte, "r", "SOLES")} = @EsDolares), 0) AS PagosLibres,
                ISNULL((SELECT TOP 1 CAST(ISNULL(p.NumeroMeses, 0) * ISNULL(p.PagoMensual, 0) AS decimal(18,2))
                        FROM dbo.Padron p
                        WHERE p.EmpresaId = @EmpresaId
                          AND LTRIM(RTRIM(p.Puesto)) = @Tienda
                          AND (@Reg IS NULL OR p.Reg = @Reg)
                          AND p.BorradoLogico = 0
                        ORDER BY CASE WHEN p.Reg = @Reg THEN 0 ELSE 1 END,
                                 CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) = 'FUTURO' THEN 1 ELSE 0 END, p.Reg DESC), 0) AS TotalContrato,
                ISNULL((SELECT SUM(CASE WHEN @EsDolares = 1 THEN COALESCE(NULLIF(r.MontoD, 0), r.MontoS, 0)
                                        ELSE COALESCE(NULLIF(r.MontoS, 0), r.MontoD, 0) END)
                        FROM dbo.Movimiento r
                        WHERE r.EmpresaId = @EmpresaId
                          AND LTRIM(RTRIM(r.Codigo)) = @Tienda
                          AND (@Reg IS NULL OR r.Reg = @Reg)
                          AND UPPER(LTRIM(RTRIM(ISNULL(r.Grupo,'')))) = @Grupo
                          AND r.Op = 'I' AND r.Serie IS NOT NULL AND ISNULL(r.Estado, 0) = 1
                          AND {string.Format(esDolaresCtaCte, "r", "SOLES")} = @EsDolares), 0) AS PagosContrato;
            """;

        await using var cmd = new SqlCommand(sql, connection, transaction);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Tienda", tienda.Trim());
        cmd.Parameters.AddWithValue("@Reg", reg > 0 ? (object)reg : DBNull.Value);
        cmd.Parameters.AddWithValue("@Grupo", grupo.Trim().ToUpperInvariant());
        cmd.Parameters.AddWithValue("@EsDolares", esDolares ? 1 : 0);
        cmd.Parameters.AddWithValue("@EsAlquiler", esAlquiler ? 1 : 0);

        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await r.ReadAsync(cancellationToken)) return 0m;

        var tieneCuotas = r.GetInt32(0) == 1;
        var saldoCuotas = Math.Max(0m, r.GetDecimal(1));
        var heredado    = Math.Max(0m, r.GetDecimal(2) - r.GetDecimal(3));
        // Solo el alquiler tiene un total pactado; el mantenimiento heredado son sus cargos de CtaCte.
        var saldoContrato = esAlquiler ? Math.Max(0m, r.GetDecimal(4) - r.GetDecimal(5)) : 0m;

        var deuda = saldoCuotas + heredado;
        return tieneCuotas ? deuda : Math.Max(deuda, saldoContrato);
    }

    /// <summary>
    /// Decide cuánto del cobro se aplica a cada cuota.
    /// <para>· Con <paramref name="asignaciones"/>: respeta el importe indicado por el cajero para
    /// cada cuota (limitado al saldo de esa cuota). Es lo que permite pagar 500 de una cuota de 1000.</para>
    /// <para>· Sin asignaciones: reparte el importe cobrado entre las cuotas indicadas (o todas las
    /// pendientes de la tienda) de la más antigua a la más nueva, dejando parcial la última que alcance.</para>
    /// </summary>
    /// <summary>
    /// Lee las cuotas candidatas y delega el reparto en <see cref="DistribucionPagoCuotas"/>,
    /// que es la regla probada aparte.
    /// </summary>
    private static async Task<IReadOnlyList<AplicacionCuota>> ResolverAplicacionesAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int empresaId,
        string tienda,
        int reg,
        string grupo,
        decimal montoCobrado,
        IReadOnlyList<int>? deudaIds,
        IReadOnlyList<PagoCuotaAsignacion>? asignaciones,
        bool aceptarSobrante,
        CancellationToken cancellationToken)
    {
        if (montoCobrado <= 0) return [];

        // Cuotas candidatas: las indicadas explícitamente o todas las pendientes de la tienda.
        var idsExplicitos = asignaciones is { Count: > 0 }
            ? asignaciones.Select(a => a.CuotaId).Distinct().ToList()
            : (deudaIds?.Distinct().ToList() ?? []);

        if (idsExplicitos.Count > 0)
        {
            await RevisarCuotasElegidasAsync(
                connection, transaction, empresaId, tienda, grupo, idsExplicitos,
                estricto: !aceptarSobrante, cancellationToken);
        }

        // Las cuotas elegidas tienen que ser de la tienda y del concepto que se cobra: sin el grupo, un recibo de
        // mantenimiento en soles podía cancelar cuotas de alquiler en dólares de la misma tienda (B-36).
        var filtro = idsExplicitos.Count > 0
            ? $"AND m.MovimientoId IN ({string.Join(",", idsExplicitos)}) AND m.Codigo = @Tienda AND m.Grupo = @Grupo"
            : "AND m.Codigo = @Tienda AND (@Reg IS NULL OR m.Reg = @Reg) AND m.Grupo = @Grupo";

        var sql = $"""
            SELECT m.MovimientoId,
                   {string.Format(SqlMontoCuota, "m")} AS Monto,
                   ISNULL((SELECT SUM(pc.Monto) FROM dbo.PagoCuota pc
                           WHERE pc.EmpresaId = m.EmpresaId
                             AND pc.CuotaId   = m.MovimientoId
                             AND pc.Anulado   = 0), 0) AS Pagado
            FROM dbo.Movimiento m
            WHERE m.EmpresaId = @EmpresaId
              AND m.Op        = 'I'
              AND m.Serie IS NULL
              AND m.Mes   IS NOT NULL
              AND m.Recibo IS NULL
              AND ISNULL(m.Estado, 0) = 0
              {filtro}
            ORDER BY m.FInicio, m.MovimientoId;
            """;

        var cuotas = new List<CuotaSaldo>();
        await using (var cmd = new SqlCommand(sql, connection, transaction))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@Tienda", tienda);
            cmd.Parameters.AddWithValue("@Reg", reg > 0 ? (object)reg : DBNull.Value);
            cmd.Parameters.AddWithValue("@Grupo", grupo.ToUpperInvariant());
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
                cuotas.Add(new CuotaSaldo(r.GetInt32(0), r.GetDecimal(1), r.GetDecimal(2)));
        }

        return DistribucionPagoCuotas.Distribuir(cuotas, montoCobrado, asignaciones, aceptarSobrante);
    }

    /// <summary>
    /// Las cuotas que eligió el cobro (con importe por cuota o solo sus ids):
    /// <para>· Una de otra tienda o de otro concepto (ALQUILER / MANTENIMIENTO) no se paga nunca (B-36).</para>
    /// <para>· Sin «aceptar sobrante», una que ya se cobró en otro recibo o que ya no existe frena el cobro: con solo los
    /// ids (sin importe por cuota) se saltaba en silencio y el recibo quedaba sin aplicarse, como el cobro repetido de
    /// B-10. Así se mira aunque la cuota no sea de las que reparte el cobro (cargos sin mes).</para>
    /// </summary>
    private static async Task RevisarCuotasElegidasAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int empresaId,
        string tienda,
        string grupo,
        IReadOnlyList<int> ids,
        bool estricto,
        CancellationToken cancellationToken)
    {
        var sql = $"""
            SELECT ISNULL(SUM(CASE WHEN LTRIM(RTRIM(ISNULL(m.Codigo, ''))) <> @Tienda
                                     OR UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))) <> @Grupo THEN 1 ELSE 0 END), 0) AS Ajenas,
                   ISNULL(SUM(CASE WHEN LTRIM(RTRIM(ISNULL(m.Codigo, ''))) = @Tienda
                                    AND UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))) = @Grupo
                                    AND (m.Recibo IS NOT NULL OR ISNULL(m.Estado, 0) = 1) THEN 1 ELSE 0 END), 0) AS YaCobradas,
                   COUNT(*) AS Encontradas
            FROM dbo.Movimiento m
            WHERE m.EmpresaId = @EmpresaId
              AND m.MovimientoId IN ({string.Join(",", ids)});
            """;

        await using var cmd = new SqlCommand(sql, connection, transaction);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Tienda", tienda.Trim());
        cmd.Parameters.AddWithValue("@Grupo", grupo.Trim().ToUpperInvariant());
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await r.ReadAsync(cancellationToken)) return;

        var ajenas = r.GetInt32(0);
        var yaCobradas = r.GetInt32(1);
        var encontradas = r.GetInt32(2);

        if (ajenas > 0)
            throw new InvalidOperationException(
                $"{ajenas} de las cuotas elegidas no son de la tienda {tienda.Trim()} o no son de {grupo.Trim().ToUpperInvariant()}: " +
                "actualice la pantalla y vuelva a elegirlas.");

        if (estricto && (yaCobradas > 0 || encontradas < ids.Count))
            throw new InvalidOperationException(DistribucionPagoCuotas.CuotasYaNoPendientes);
    }

    public async Task<IReadOnlyList<Movimiento>> ListarMovimientosAsync(
        int empresaId,
        string tienda,
        string? grupo,
        CancellationToken cancellationToken = default)
    {
        var grupoFilter = grupo is not null ? " AND Grupo = @Grupo" : string.Empty;
        var sql = $"""
            SELECT MovimientoId, Recibo, Fecha, Op, DNI, Afiliado, Concepto, Codigo,
                   Obs, MontoS, MontoD, TC, Soles, Moneda, Grupo, Reg, Piso,
                   FInicio, FFinal, Usuario, Estado, FechaCreacion
            FROM dbo.Movimiento
            WHERE EmpresaId = @EmpresaId
              AND Codigo = @Tienda{grupoFilter}
            ORDER BY FechaCreacion DESC;
            """;

        var items = new List<Movimiento>();
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Tienda", tienda);
        if (grupo is not null)
            command.Parameters.AddWithValue("@Grupo", grupo);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            items.Add(MapMovimiento(reader));

        return items;
    }

    public async Task<Movimiento?> ObtenerPorReciboAsync(
        int empresaId,
        string recibo,
        CancellationToken cancellationToken = default)
    {
        // Igual que la reimpresión: vale «CO-00068» o solo «68», que es como lo dicta el
        // inquilino por teléfono y como se escribía en FoxPro.
        var texto = recibo.Trim();
        int? soloNumero = texto.Length > 0 && texto.All(char.IsDigit) && int.TryParse(texto, out var n) ? n : null;

        const string sql = """
            SELECT TOP 1 MovimientoId, Recibo, Fecha, Op, DNI, Afiliado, Concepto, Codigo,
                   Obs, MontoS, MontoD, TC, Soles, Moneda, Grupo, Reg, Piso,
                   FInicio, FFinal, Usuario, Estado, FechaCreacion
            FROM dbo.Movimiento
            WHERE EmpresaId = @EmpresaId
              AND (LTRIM(RTRIM(ISNULL(Recibo, ''))) = @Recibo
                   OR (@Numero IS NOT NULL AND Serie IS NOT NULL
                       AND TRY_CAST(SUBSTRING(LTRIM(RTRIM(Recibo)),
                                              CHARINDEX('-', LTRIM(RTRIM(Recibo))) + 1, 20) AS int) = @Numero))
            -- Las cuotas canceladas llevan el numero del recibo que las pago: el recibo real
            -- es el que tiene Serie, y es el que debe devolverse (y anularse).
            ORDER BY CASE WHEN Serie IS NOT NULL THEN 0 ELSE 1 END, MovimientoId;
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Recibo", texto);
        command.Parameters.AddWithValue("@Numero", (object?)soloNumero ?? DBNull.Value);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? MapMovimiento(reader) : null;
    }

    public async Task<EgresoCajaMovimiento?> ObtenerEgresoCajaPorReciboAsync(
        int empresaId,
        string recibo,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT TOP 1
                MovimientoId,
                ISNULL(Recibo,'')      AS Recibo,
                Fecha,
                ISNULL(Op,'')          AS Op,
                ISNULL(Codigo,'')      AS Codigo,
                ISNULL(CCodigo,'')     AS CCodigo,
                ISNULL(DNI,'')         AS DNI,
                ISNULL(Afiliado,'')    AS Afiliado,
                ISNULL(Concepto,'')    AS Concepto,
                ISNULL(Grupo,'')       AS Grupo,
                ISNULL(MontoS, 0)      AS MontoS,
                ISNULL(MontoD, 0)      AS MontoD,
                ISNULL(Moneda,'')      AS Moneda,
                Reg,
                ISNULL(Obs,'')         AS Obs,
                ISNULL(Serie,'')       AS Serie,
                Estado,
                FechaCreacion,
                FechaAnu,
                -- El valor exacto (cuatro decimales) sale del histórico por el número.
                COALESCE((SELECT t.Valor FROM dbo.TipoCambioDia t
                          WHERE t.TipoCambioDiaId = Movimiento.TipoCambioDiaId),
                         NULLIF(TC, 0))  AS TipoCambio,
                TipoCambioDiaId
            FROM dbo.Movimiento
            WHERE EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(Recibo))) = UPPER(@Recibo)
              AND UPPER(LTRIM(RTRIM(Op))) = 'EC';
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Recibo", recibo.Trim());

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? MapEgresoCaja(reader) : null;
    }

    public async Task<(int MovimientoId, string Recibo)> GrabarEgresoCajaAsync(
        int empresaId,
        string? recibo,
        DateTime fecha,
        string? codigo,
        string? ccodigo,
        string? dni,
        string? afiliado,
        string? concepto,
        string? grupo,
        decimal monto,
        string moneda,
        int? reg,
        string? obs,
        string usuario,
        bool? efectivo,
        string? cheque,
        string? banco,
        string? ctacte,
        decimal? tipoCambio,
        int? tipoCambioDiaId,
        bool conservarTipoCambio,
        CancellationToken cancellationToken = default)
    {
        var grupoNormalizado = string.IsNullOrWhiteSpace(grupo) ? string.Empty : grupo.Trim().ToUpperInvariant();
        var seriePrefix = ResolveEgresoCajaSerie(grupoNormalizado);

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var transaction = connection.BeginTransaction();

        try
        {
            var esNuevo = string.IsNullOrWhiteSpace(recibo);
            var reciboFinal = esNuevo
                ? await GenerarReciboEgresoCajaAsync(connection, transaction, empresaId, seriePrefix, cancellationToken)
                : recibo!.Trim().ToUpperInvariant();

            int? existingId = null;
            var existingActivo = true;
            const string checkSql = """
                SELECT TOP 1 MovimientoId, CAST(ISNULL(Estado, 1) AS int) AS Activo
                FROM dbo.Movimiento
                WHERE EmpresaId = @EmpresaId
                  AND UPPER(LTRIM(RTRIM(Recibo))) = UPPER(@Recibo)
                  AND UPPER(LTRIM(RTRIM(Op))) = 'EC';
                """;

            await using (var checkCmd = new SqlCommand(checkSql, connection, transaction))
            {
                checkCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                checkCmd.Parameters.AddWithValue("@Recibo", reciboFinal);
                await using var checkReader = await checkCmd.ExecuteReaderAsync(cancellationToken);
                if (await checkReader.ReadAsync(cancellationToken))
                {
                    existingId = checkReader.GetInt32(0);
                    existingActivo = checkReader.GetInt32(1) == 1;
                }
            }

            // Un egreso nuevo nunca pisa otro: el número sale con candado, pero si aun así
            // existiera, se rechaza en vez de sobrescribir el egreso de otro cajero.
            if (esNuevo && existingId.HasValue)
                throw new InvalidOperationException(
                    $"El número {reciboFinal} ya está en uso. Vuelva a grabar para tomar el siguiente.");

            // Modificar un egreso anulado lo reactivaba en silencio.
            if (existingId.HasValue && !existingActivo)
                throw new InvalidOperationException(
                    $"El egreso {reciboFinal} está anulado: no se puede modificar.");

            if (existingId.HasValue)
            {
                const string updateSql = """
                    UPDATE dbo.Movimiento SET
                        Fecha       = @Fecha,
                        Codigo      = COALESCE(@Codigo, Codigo),
                        CCodigo     = COALESCE(@CCodigo, CCodigo),
                        DNI         = COALESCE(@DNI, DNI),
                        Afiliado    = COALESCE(@Afiliado, Afiliado),
                        Concepto    = COALESCE(@Concepto, Concepto),
                        Grupo       = COALESCE(@Grupo, Grupo),
                        MontoS      = @MontoS,
                        MontoD      = @MontoD,
                        Moneda      = @Moneda,
                        Reg         = COALESCE(@Reg, Reg),
                        Obs         = COALESCE(@Obs, Obs),
                        Serie       = @Serie,
                        Usuario     = @Usuario,
                        Estado      = 1,
                        FechaMod    = GETDATE(),
                        FechaAnu    = NULL,
                        -- Si solo se corrige otro dato conserva el tipo de cambio con que se registró.
                        TC              = CASE WHEN @ConservarTc = 1 THEN TC  ELSE @TC END,
                        T_C             = CASE WHEN @ConservarTc = 1 THEN T_C ELSE @TC END,
                        TipoCambioDiaId = CASE WHEN @ConservarTc = 1 THEN TipoCambioDiaId ELSE @TipoCambioDiaId END
                    WHERE MovimientoId = @MovimientoId;
                    """;

                await using var updateCmd = new SqlCommand(updateSql, connection, transaction);
                updateCmd.Parameters.AddWithValue("@MovimientoId", existingId.Value);
                AddEgresoCajaParams(updateCmd, fecha, codigo, ccodigo, dni, afiliado, concepto, grupoNormalizado, monto, moneda, reg, obs, usuario, seriePrefix);
                AddEgresoTipoCambioParams(updateCmd, tipoCambio, tipoCambioDiaId, conservarTipoCambio);
                await updateCmd.ExecuteNonQueryAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return (existingId.Value, reciboFinal);
            }

            // TC y T_C llevan el valor como en los cobros; el exacto, con sus cuatro decimales,
            // queda en TipoCambioDia por el número.
            const string insertSql = """
                INSERT INTO dbo.Movimiento
                    (EmpresaId, Recibo, Fecha, Op, Codigo, CCodigo, DNI, Afiliado, Concepto, Grupo,
                     MontoS, MontoD, Moneda, Reg, Obs, Serie, Usuario, Estado, FechaCreacion, FechaMod,
                     TC, T_C, TipoCambioDiaId)
                VALUES
                    (@EmpresaId, @Recibo, @Fecha, 'EC', @Codigo, @CCodigo, @DNI, @Afiliado, @Concepto, @Grupo,
                     @MontoS, @MontoD, @Moneda, @Reg, @Obs, @Serie, @Usuario, 1, GETDATE(), GETDATE(),
                     @TC, @TC, @TipoCambioDiaId);
                SELECT CAST(SCOPE_IDENTITY() AS int);
                """;

            await using var insertCmd = new SqlCommand(insertSql, connection, transaction);
            insertCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            insertCmd.Parameters.AddWithValue("@Recibo", reciboFinal);
            AddEgresoCajaParams(insertCmd, fecha, codigo, ccodigo, dni, afiliado, concepto, grupoNormalizado, monto, moneda, reg, obs, usuario, seriePrefix);
            AddEgresoTipoCambioParams(insertCmd, tipoCambio, tipoCambioDiaId, conservar: false);
            var newId = Convert.ToInt32(await insertCmd.ExecuteScalarAsync(cancellationToken));
            await transaction.CommitAsync(cancellationToken);
            return (newId, reciboFinal);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<int> AnularEgresoCajaAsync(
        int empresaId,
        int usuarioId,
        string recibo,
        string usuario,
        string? motivo,
        CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await EsquemaFase2.AsegurarAsync(connection, cancellationToken);
        await using var transaction = connection.BeginTransaction();

        try
        {
            // El egreso vigente con ese número, bloqueado hasta el final: dos anulaciones a la vez no dejan dos registros.
            const string selectSql = """
                SELECT TOP 1 MovimientoId, Recibo, Fecha, Op, DNI, Afiliado, Concepto, Codigo,
                       Obs, MontoS, MontoD, TC, Soles, Moneda, Grupo, Reg, Piso,
                       FInicio, FFinal, Usuario, Estado, FechaCreacion
                FROM dbo.Movimiento WITH (UPDLOCK, ROWLOCK)
                WHERE EmpresaId = @EmpresaId
                  AND UPPER(LTRIM(RTRIM(Recibo))) = UPPER(@Recibo)
                  AND UPPER(LTRIM(RTRIM(Op))) = 'EC'
                  AND ISNULL(Estado, 1) <> 0;
                """;

            Movimiento? mov = null;
            await using (var selectCmd = new SqlCommand(selectSql, connection, transaction))
            {
                selectCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                selectCmd.Parameters.AddWithValue("@Recibo", recibo.Trim());
                await using var reader = await selectCmd.ExecuteReaderAsync(cancellationToken);
                if (await reader.ReadAsync(cancellationToken))
                    mov = MapMovimiento(reader);
            }

            if (mov is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return 0;
            }

            // Antes se reemplazaban el beneficiario y el concepto por «ANULADO» y el importe por 0:
            // el reporte de anulados ya no podía decir a quién era el egreso ni por cuánto
            // (FoxPro conservaba el beneficiario). Estado = 0 y FechaAnu bastan para excluirlo de
            // la caja; el usuario sigue siendo el que lo registró.
            var sql = $"""
                UPDATE dbo.Movimiento
                SET Estado = 0,
                    FechaAnu = {HoraPeru.SqlHoy},
                    FechaMod = {HoraPeru.SqlHoy}
                WHERE EmpresaId = @EmpresaId
                  AND MovimientoId = @MovimientoId
                  AND ISNULL(Estado, 1) <> 0;
                """;

            int filas;
            await using (var command = new SqlCommand(sql, connection, transaction))
            {
                command.Parameters.AddWithValue("@EmpresaId", empresaId);
                command.Parameters.AddWithValue("@MovimientoId", mov.MovimientoId);
                filas = await command.ExecuteNonQueryAsync(cancellationToken);
            }

            if (filas > 0)
            {
                await RegistrarAnulacionReciboAsync(
                    connection, transaction, empresaId, usuarioId, usuario, motivo, mov, 0, 0, null, cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return filas;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    // ── Private helpers ───────────────────────────────────────────────────────

    private static async Task<string> GenerarReciboAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int empresaId,
        string prefix,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT ISNULL(MAX(
                TRY_CAST(SUBSTRING(Recibo, CHARINDEX('-', Recibo) + 1, 10) AS int)
            ), 0) + 1
            FROM dbo.Movimiento WITH (UPDLOCK, HOLDLOCK)
            WHERE EmpresaId = @EmpresaId
              AND Op = 'I'
              AND Recibo LIKE @Prefix + '-%';
            """;

        await using var cmd = new SqlCommand(sql, connection, transaction);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Prefix", prefix);
        var next = (int)(await cmd.ExecuteScalarAsync(cancellationToken))!;
        return $"{prefix}-{next:D5}";
    }

    private static string ResolveEgresoCajaSerie(string grupo)
        => string.Equals(grupo, "ALQUILER", StringComparison.OrdinalIgnoreCase) ? "EC" : "EC1";

    /// <summary>Normaliza cualquier variante ('Soles', 'MN', 'Dolares', 'ME', 'US$') a SOLES | DOLARES.</summary>
    private static string NormalizarMoneda(string? moneda)
    {
        var v = (moneda ?? string.Empty).Trim().ToUpperInvariant();
        if (v.Length == 0) return "SOLES";
        if (v == "ME" || v == "$" || v.StartsWith('D') || v.StartsWith("US")) return "DOLARES";
        return "SOLES";
    }

    private static async Task<string> GenerarReciboEgresoCajaAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int empresaId,
        string prefix,
        CancellationToken cancellationToken)
    {
        // Con candado, como los recibos de cobranza: sin él dos cajeros tomaban el mismo número
        // y el segundo egreso sobrescribía al primero.
        const string sql = """
            SELECT ISNULL(MAX(
                TRY_CAST(SUBSTRING(Recibo, LEN(@Prefix) + 2, 20) AS int)
            ), 0) + 1
            FROM dbo.Movimiento WITH (UPDLOCK, HOLDLOCK)
            WHERE EmpresaId = @EmpresaId
              AND Op = 'EC'
              AND Recibo LIKE @Prefix + '-%';
            """;

        await using var cmd = new SqlCommand(sql, connection, transaction);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Prefix", prefix);
        var next = Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken));
        return $"{prefix}-{next:D4}";
    }

    private static void AddEgresoCajaParams(
        SqlCommand command,
        DateTime fecha,
        string? codigo,
        string? ccodigo,
        string? dni,
        string? afiliado,
        string? concepto,
        string? grupo,
        decimal monto,
        string moneda,
        int? reg,
        string? obs,
        string usuario,
        string serie)
    {
        command.Parameters.AddWithValue("@Fecha", fecha);
        command.Parameters.AddWithValue("@Codigo", string.IsNullOrWhiteSpace(codigo) ? DBNull.Value : codigo.Trim());
        command.Parameters.AddWithValue("@CCodigo", string.IsNullOrWhiteSpace(ccodigo) ? DBNull.Value : ccodigo.Trim());
        command.Parameters.AddWithValue("@DNI", string.IsNullOrWhiteSpace(dni) ? DBNull.Value : dni.Trim());
        command.Parameters.AddWithValue("@Afiliado", string.IsNullOrWhiteSpace(afiliado) ? DBNull.Value : afiliado.Trim());
        command.Parameters.AddWithValue("@Concepto", string.IsNullOrWhiteSpace(concepto) ? DBNull.Value : concepto.Trim());
        command.Parameters.AddWithValue("@Grupo", string.IsNullOrWhiteSpace(grupo) ? DBNull.Value : grupo.Trim().ToUpperInvariant());
        // Un egreso en dólares va en MontoD. Antes todo iba a MontoS y los reportes de caja
        // lo sumaban como soles (FoxPro separaba por la moneda).
        var enDolares = Monedas.EsDolares(moneda);
        command.Parameters.AddWithValue("@MontoS", enDolares ? 0m : monto);
        command.Parameters.AddWithValue("@MontoD", enDolares ? monto : 0m);
        command.Parameters.AddWithValue("@Moneda", Monedas.Normalizar(moneda));
        command.Parameters.AddWithValue("@Reg", reg.HasValue ? reg.Value : DBNull.Value);
        command.Parameters.AddWithValue("@Obs", string.IsNullOrWhiteSpace(obs) ? DBNull.Value : obs.Trim());
        command.Parameters.AddWithValue("@Usuario", usuario);
        command.Parameters.AddWithValue("@Serie", serie);
    }

    /// <summary>El tipo de cambio del día de un egreso en dólares (null en soles).</summary>
    private static void AddEgresoTipoCambioParams(SqlCommand command, decimal? tipoCambio, int? tipoCambioDiaId, bool conservar)
    {
        var tc = command.Parameters.Add("@TC", System.Data.SqlDbType.Decimal);
        tc.Precision = 10;
        tc.Scale = 4;
        tc.Value = (object?)tipoCambio ?? DBNull.Value;
        command.Parameters.Add("@TipoCambioDiaId", System.Data.SqlDbType.Int).Value = (object?)tipoCambioDiaId ?? DBNull.Value;
        command.Parameters.Add("@ConservarTc", System.Data.SqlDbType.Bit).Value = conservar;
    }

    private static EgresoCajaMovimiento MapEgresoCaja(SqlDataReader r) => new()
    {
        MovimientoId = r.GetInt32(0),
        Recibo       = r.IsDBNull(1)  ? null : r.GetString(1),
        Fecha        = r.IsDBNull(2)  ? null : r.GetDateTime(2),
        Op           = r.IsDBNull(3)  ? null : r.GetString(3),
        Codigo       = r.IsDBNull(4)  ? null : r.GetString(4),
        CCodigo      = r.IsDBNull(5)  ? null : r.GetString(5),
        DNI          = r.IsDBNull(6)  ? null : r.GetString(6),
        Afiliado     = r.IsDBNull(7)  ? null : r.GetString(7),
        Concepto     = r.IsDBNull(8)  ? null : r.GetString(8),
        Grupo        = r.IsDBNull(9)  ? null : r.GetString(9),
        MontoS       = r.IsDBNull(10) ? null : r.GetDecimal(10),
        MontoD       = r.IsDBNull(11) ? null : r.GetDecimal(11),
        Moneda       = r.IsDBNull(12) ? null : r.GetString(12),
        Reg          = r.IsDBNull(13) ? null : r.GetInt32(13),
        Obs          = r.IsDBNull(14) ? null : r.GetString(14),
        Serie        = r.IsDBNull(15) ? null : r.GetString(15),
        Estado       = !r.IsDBNull(16) && r.GetBoolean(16),
        FechaCreacion = r.GetDateTime(17),
        FechaAnu     = r.FieldCount > 18 && !r.IsDBNull(18) ? r.GetDateTime(18) : null,
        TipoCambio      = r.FieldCount > 19 && !r.IsDBNull(19) ? r.GetDecimal(19) : null,
        TipoCambioDiaId = r.FieldCount > 20 && !r.IsDBNull(20) ? r.GetInt32(20) : null,
    };

    public async Task<IReadOnlyList<GaleriaApi.Domain.Entities.DeudaPendiente>> ObtenerDeudasPendientesAsync(
        int empresaId,
        string tienda,
        int? reg,
        string grupo,
        CancellationToken cancellationToken = default)
    {
        // Se devuelve además cuánto se ha pagado ya de cada cuota (pagos parciales) para
        // que Cobranzas muestre el saldo real pendiente de cada mes.
        var sql = $"""
            SELECT m.MovimientoId, m.Fecha, m.FInicio, m.FFinal, m.MontoS, m.MontoD,
                   UPPER(ISNULL(m.Moneda,'SOLES')), m.Mes, m.Anno,
                   {string.Format(SqlMontoCuota, "m")} AS Monto,
                   ISNULL((SELECT SUM(pc.Monto) FROM dbo.PagoCuota pc
                           WHERE pc.EmpresaId = m.EmpresaId
                             AND pc.CuotaId   = m.MovimientoId
                             AND pc.Anulado   = 0), 0) AS Pagado,
                   LTRIM(RTRIM(ISNULL(m.Concepto, ''))) AS Concepto,
                   CAST(CASE WHEN {SqlVencimiento.CuotaVencida("m")} THEN 1 ELSE 0 END AS bit) AS Vencida
            FROM dbo.Movimiento m
            WHERE m.EmpresaId = @EmpresaId
              AND m.Codigo    = @Tienda
              AND (@Reg IS NULL OR m.Reg = @Reg)
              AND m.Grupo     = @Grupo
              AND m.Recibo IS NULL
              AND ISNULL(m.Estado, 0) = 0
              AND m.Op = 'I'
            ORDER BY m.FInicio, m.MovimientoId;
            """;

        var items = new List<GaleriaApi.Domain.Entities.DeudaPendiente>();
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await AsegurarPagoCuotaAsync(connection, null, cancellationToken);
        await using var cmd = new SqlCommand(sql, connection);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Tienda", tienda);
        cmd.Parameters.AddWithValue("@Reg", reg.HasValue ? (object)reg.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@Grupo", grupo.ToUpperInvariant());

        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await r.ReadAsync(cancellationToken))
        {
            items.Add(new GaleriaApi.Domain.Entities.DeudaPendiente(
                MovimientoId: r.GetInt32(0),
                Fecha:        r.GetDateTime(1),
                FInicio:      r.IsDBNull(2) ? null : r.GetDateTime(2),
                FFinal:       r.IsDBNull(3) ? null : r.GetDateTime(3),
                MontoS:       r.IsDBNull(4) ? null : r.GetDecimal(4),
                MontoD:       r.IsDBNull(5) ? null : r.GetDecimal(5),
                Moneda:       r.GetString(6),
                Mes:          r.IsDBNull(7) ? null : (int.TryParse(r.GetString(7), out var mes) ? mes : (int?)null),
                Anno:         r.IsDBNull(8) ? null : (int.TryParse(r.GetValue(8)?.ToString(), out var anno) ? anno : (int?)null),
                Monto:        r.IsDBNull(9)  ? 0m : r.GetDecimal(9),
                Pagado:       r.IsDBNull(10) ? 0m : r.GetDecimal(10),
                Concepto:     r.IsDBNull(11) ? string.Empty : r.GetString(11),
                Vencida:      !r.IsDBNull(12) && r.GetBoolean(12)
            ));
        }
        return items;
    }

    /// <summary>
    /// Todas las cuotas del contrato (pendientes, parciales y canceladas) con su saldo y los
    /// pagos que las cubrieron. Alimenta el historial que se imprime en el recibo del cliente.
    /// </summary>
    public async Task<IReadOnlyList<CuotaEstado>> ObtenerCuotasEstadoAsync(
        int empresaId,
        string tienda,
        int? reg,
        string grupo,
        CancellationToken cancellationToken = default)
    {
        var sql = $"""
            SELECT m.MovimientoId, m.Fecha, m.FInicio, m.FFinal, m.Mes, m.Anno,
                   UPPER(ISNULL(m.Moneda,'SOLES')) AS Moneda,
                   {string.Format(SqlMontoCuota, "m")} AS Monto,
                   ISNULL((SELECT SUM(pc.Monto) FROM dbo.PagoCuota pc
                           WHERE pc.EmpresaId = m.EmpresaId
                             AND pc.CuotaId   = m.MovimientoId
                             AND pc.Anulado   = 0), 0) AS Pagado,
                   ISNULL(m.Estado, 0) AS Cancelada,
                   m.Recibo, m.FechaMod
            FROM dbo.Movimiento m
            WHERE m.EmpresaId = @EmpresaId
              AND m.Codigo    = @Tienda
              AND (@Reg IS NULL OR m.Reg = @Reg)
              AND m.Grupo     = @Grupo
              AND m.Op        = 'I'
              AND m.Serie IS NULL
              AND m.Mes   IS NOT NULL
            ORDER BY m.FInicio, m.MovimientoId;

            SELECT pc.CuotaId, pc.Recibo, pc.Fecha, pc.Monto, pc.Usuario
            FROM dbo.PagoCuota pc
            JOIN dbo.Movimiento m ON m.MovimientoId = pc.CuotaId AND m.EmpresaId = pc.EmpresaId
            WHERE pc.EmpresaId = @EmpresaId
              AND pc.Anulado   = 0
              AND m.Codigo     = @Tienda
              AND (@Reg IS NULL OR m.Reg = @Reg)
              AND m.Grupo      = @Grupo
            ORDER BY pc.Fecha, pc.PagoCuotaId;
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await AsegurarPagoCuotaAsync(connection, null, cancellationToken);
        await using var cmd = new SqlCommand(sql, connection);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Tienda", tienda);
        cmd.Parameters.AddWithValue("@Reg", reg.HasValue && reg.Value > 0 ? (object)reg.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@Grupo", grupo.ToUpperInvariant());

        var cabeceras = new List<(int Id, DateTime Fecha, DateTime? FInicio, DateTime? FFinal,
                                  int? Mes, int? Anno, string Moneda, decimal Monto, decimal Pagado,
                                  bool Cancelada, string? Recibo, DateTime? FechaMod)>();
        var pagosPorCuota = new Dictionary<int, List<CuotaPago>>();

        await using (var r = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            while (await r.ReadAsync(cancellationToken))
            {
                cabeceras.Add((
                    r.GetInt32(0),
                    r.GetDateTime(1),
                    r.IsDBNull(2) ? null : r.GetDateTime(2),
                    r.IsDBNull(3) ? null : r.GetDateTime(3),
                    r.IsDBNull(4) ? null : (int.TryParse(r.GetString(4), out var mes) ? mes : (int?)null),
                    r.IsDBNull(5) ? null : (int.TryParse(r.GetValue(5)?.ToString(), out var anno) ? anno : (int?)null),
                    r.GetString(6),
                    r.IsDBNull(7) ? 0m : r.GetDecimal(7),
                    r.IsDBNull(8) ? 0m : r.GetDecimal(8),
                    !r.IsDBNull(9) && r.GetBoolean(9),
                    r.IsDBNull(10) ? null : r.GetString(10).Trim(),
                    r.IsDBNull(11) ? null : r.GetDateTime(11)));
            }

            if (await r.NextResultAsync(cancellationToken))
            {
                while (await r.ReadAsync(cancellationToken))
                {
                    var cuotaId = r.GetInt32(0);
                    if (!pagosPorCuota.TryGetValue(cuotaId, out var lista))
                        pagosPorCuota[cuotaId] = lista = [];
                    lista.Add(new CuotaPago(
                        Recibo:  r.IsDBNull(1) ? null : r.GetString(1).Trim(),
                        Fecha:   r.GetDateTime(2),
                        Monto:   r.GetDecimal(3),
                        Usuario: r.IsDBNull(4) ? null : r.GetString(4)));
                }
            }
        }

        var items = new List<CuotaEstado>(cabeceras.Count);
        foreach (var c in cabeceras)
        {
            var pagos = pagosPorCuota.TryGetValue(c.Id, out var lista) ? lista : [];

            // Cuotas canceladas antes de existir el detalle de pagos: se muestran como
            // pagadas por completo con el recibo que las canceló.
            var pagado = c.Pagado;
            if (pagos.Count == 0 && c.Cancelada)
            {
                pagado = c.Monto;
                pagos  = [new CuotaPago(c.Recibo, c.FechaMod ?? c.Fecha, c.Monto, null)];
            }

            items.Add(new CuotaEstado(
                MovimientoId: c.Id,
                Fecha:        c.Fecha,
                FInicio:      c.FInicio,
                FFinal:       c.FFinal,
                Mes:          c.Mes,
                Anno:         c.Anno,
                Moneda:       c.Moneda,
                Monto:        c.Monto,
                Pagado:       pagado,
                Cancelada:    c.Cancelada,
                Recibo:       c.Recibo,
                Pagos:        pagos));
        }
        return items;
    }

    private static async Task ActualizarSituacionActualAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int empresaId,
        string tienda,
        int reg,
        string grupo,
        decimal monto,
        string moneda,
        decimal tipoCambio,
        decimal montoSoles,
        CancellationToken cancellationToken)
    {
        bool pagoEnSoles = string.Equals(moneda, "SOLES", StringComparison.OrdinalIgnoreCase);

        // Convertir monto a dólares para actualizar ACuenta (sólo aplica a contratos en dólares)
        decimal montoEnDolares = pagoEnSoles && tipoCambio > 0
            ? monto / tipoCambio
            : pagoEnSoles
            ? 0m   // Soles sin TC: no acumular ACuenta en dólares
            : monto;

        // montoSoles para descontar SaldoSoles
        decimal montoEnSoles = montoSoles > 0 ? montoSoles
            : pagoEnSoles ? monto
            : tipoCambio > 0 ? monto * tipoCambio : monto;

        // Solo actualizamos SituacionActual para ALQUILER (MANTENIMIENTO tiene TotalSoles)
        bool esAlquiler = grupo.StartsWith("ALQ", StringComparison.OrdinalIgnoreCase);
        var regParameter = reg > 0 ? (object)reg : DBNull.Value;

        if (esAlquiler)
        {
            // Actualiza SA si existe; si no existe (tiendas web nuevas sin SA previa),
            // la crea desde los datos del contrato activo en Padron (self-healing).
            const string sql = """
                UPDATE dbo.SituacionActual
                SET
                    ACuenta       = ACuenta + @MontoPago,
                    SaldoDolares  = CASE WHEN TotalDolares > 0
                                         THEN TotalDolares - (ACuenta + @MontoPago)
                                         ELSE 0 END,
                    SaldoSoles    = CASE WHEN SaldoSoles IS NOT NULL
                                         THEN SaldoSoles - @MontoSoles
                                         ELSE NULL END,
                    R1 = CASE WHEN TotalDolares > 0
                              THEN ROUND((ACuenta + @MontoPago) * Meses / TotalDolares, 4)
                              ELSE 0 END,
                    R2 = Meses - CASE WHEN TotalDolares > 0
                                      THEN ROUND((ACuenta + @MontoPago) * Meses / TotalDolares, 4)
                                      ELSE 0 END,
                    R3 = CEILING(DATEDIFF(day, FechaInicio, GETDATE()) / 30.0)
                       - CASE WHEN TotalDolares > 0
                              THEN ROUND((ACuenta + @MontoPago) * Meses / TotalDolares, 4)
                              ELSE 0 END
                WHERE EmpresaId = @EmpresaId
                  AND Tienda    = @Tienda
                  AND (@Reg IS NULL OR Reg = @Reg OR Reg IS NULL);

                IF @@ROWCOUNT = 0
                BEGIN
                    INSERT INTO dbo.SituacionActual
                        (EmpresaId, Tienda, Reg, Nombre,
                         FechaInicio, FechaFin, Meses, Mensual,
                         TotalDolares, TotalSoles,
                         ACuenta, SaldoDolares, SaldoSoles,
                         Area, R1, R2, R3, R3Soles, R3Dolares, Periodo,
                         Situacion, Estado, CreatedAt)
                    SELECT TOP 1
                        @EmpresaId,
                        LTRIM(RTRIM(Puesto)),
                        ISNULL(Reg, 0),
                        Nombre,
                        FechaInicio,
                        FechaFin,
                        ISNULL(NumeroMeses, 0),
                        PagoMensual,
                        CASE WHEN UPPER(ISNULL(Moneda,'')) = 'DOLARES'
                             THEN ISNULL(PagoMensual,0) * ISNULL(NumeroMeses,0) ELSE 0 END,
                        CASE WHEN UPPER(ISNULL(Moneda,'')) <> 'DOLARES'
                             THEN ISNULL(PagoMensual,0) * ISNULL(NumeroMeses,0) ELSE 0 END,
                        @MontoPago,
                        CASE WHEN UPPER(ISNULL(Moneda,'')) = 'DOLARES'
                             THEN ISNULL(PagoMensual,0) * ISNULL(NumeroMeses,0) - @MontoPago
                             ELSE 0 END,
                        CASE WHEN UPPER(ISNULL(Moneda,'')) <> 'DOLARES'
                             THEN ISNULL(PagoMensual,0) * ISNULL(NumeroMeses,0) - @MontoSoles
                             ELSE 0 END,
                        0, 0, 0, 0, 0, 0, 0,
                        'ACTUAL',
                        'SALDO',
                        GETDATE()
                    FROM dbo.PadronActivo
                    WHERE EmpresaId = @EmpresaId
                      AND LTRIM(RTRIM(Puesto)) = @Tienda
                      AND (@Reg IS NULL OR Reg = @Reg OR Reg IS NULL)
                      AND ISNULL(Activo,'') <> 'N';
                END
                """;

            await using var cmd = new SqlCommand(sql, connection, transaction);
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@Tienda", tienda);
            cmd.Parameters.AddWithValue("@Reg", regParameter);
            cmd.Parameters.AddWithValue("@MontoPago", montoEnDolares);
            cmd.Parameters.AddWithValue("@MontoSoles", montoEnSoles);
            await cmd.ExecuteNonQueryAsync(cancellationToken);

            // Marcar CANCELADO cuando:
            // a) Todas las deudas mensuales generadas (Movimiento.Mes IS NOT NULL) están pagadas, O
            // b) SituacionActual.SaldoDolares <= 0 (datos FoxPro sin deudas por fila).
            // La condición (a) funciona para tiendas nuevas sin fila en SituacionActual.
            const string updatePadronSql = """
                UPDATE p
                SET p.CancelaAlquiler = CASE
                        WHEN NOT EXISTS (
                            -- Quedan cuotas pendientes generadas por Deuda Alquiler
                            SELECT 1
                            FROM dbo.Movimiento m
                            WHERE m.EmpresaId = @EmpresaId
                              AND LTRIM(RTRIM(m.Codigo)) = LTRIM(RTRIM(p.Puesto))
                              AND (m.Reg IS NULL OR p.Reg IS NULL OR m.Reg = p.Reg)
                              AND UPPER(LTRIM(RTRIM(m.Grupo))) = 'ALQUILER'
                              AND m.Op = 'I'
                              AND m.Recibo IS NULL
                              AND ISNULL(m.Estado, 0) = 0
                              AND m.Mes IS NOT NULL
                        ) AND EXISTS (
                            -- Hay al menos una cuota generada (pagada o pendiente)
                            SELECT 1
                            FROM dbo.Movimiento m2
                            WHERE m2.EmpresaId = @EmpresaId
                              AND LTRIM(RTRIM(m2.Codigo)) = LTRIM(RTRIM(p.Puesto))
                              AND (m2.Reg IS NULL OR p.Reg IS NULL OR m2.Reg = p.Reg)
                              AND UPPER(LTRIM(RTRIM(m2.Grupo))) = 'ALQUILER'
                              AND m2.Op = 'I'
                              AND m2.Mes IS NOT NULL
                        ) THEN 'CANCELADO'
                        WHEN EXISTS (
                            -- Fallback FoxPro: contrato en dólares con saldo cero (solo aplica a contratos dollar)
                            SELECT 1
                            FROM dbo.SituacionActual sa
                            WHERE sa.EmpresaId = @EmpresaId
                              AND sa.Tienda    = LTRIM(RTRIM(p.Puesto))
                              AND (@Reg IS NULL OR sa.Reg = @Reg OR sa.Reg IS NULL)
                              AND sa.TotalDolares > 0
                              AND sa.SaldoDolares <= 0
                        ) THEN 'CANCELADO'
                        ELSE p.CancelaAlquiler
                    END
                FROM dbo.PadronActivo p
                WHERE p.EmpresaId = @EmpresaId
                  AND LTRIM(RTRIM(p.Puesto)) = @Tienda
                  AND (@Reg IS NULL OR p.Reg = @Reg)
                  AND ISNULL(p.Activo, '') <> 'N';
                """;

            await using var padronCmd = new SqlCommand(updatePadronSql, connection, transaction);
            padronCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            padronCmd.Parameters.AddWithValue("@Tienda", tienda);
            padronCmd.Parameters.AddWithValue("@Reg", regParameter);
            await padronCmd.ExecuteNonQueryAsync(cancellationToken);
        }
        else
        {
            // MANTENIMIENTO: actualizar SaldoSoles
            const string sql = """
                UPDATE dbo.SituacionActual
                SET SaldoSoles = SaldoSoles - @MontoPago
                WHERE EmpresaId = @EmpresaId
                  AND Tienda    = @Tienda
                  AND (@Reg IS NULL OR Reg = @Reg);
                """;

            await using var cmd = new SqlCommand(sql, connection, transaction);
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@Tienda", tienda);
            cmd.Parameters.AddWithValue("@Reg", regParameter);
            cmd.Parameters.AddWithValue("@MontoPago", pagoEnSoles ? monto : monto * tipoCambio);
            await cmd.ExecuteNonQueryAsync(cancellationToken);

            // Solo marcar CANCELADO cuando el saldo de soles quedó en cero (pago completo)
            const string updatePadronSql = """
                UPDATE p
                SET p.CancelaMantenimiento = CASE
                        WHEN sa.SaldoSoles <= 0 THEN 'CANCELADO'
                        ELSE p.CancelaMantenimiento
                    END
                FROM dbo.PadronActivo p
                LEFT JOIN dbo.SituacionActual sa
                       ON sa.EmpresaId = p.EmpresaId
                      AND sa.Tienda    = LTRIM(RTRIM(p.Puesto))
                      AND (@Reg IS NULL OR sa.Reg = p.Reg)
                WHERE p.EmpresaId = @EmpresaId
                  AND LTRIM(RTRIM(p.Puesto)) = @Tienda
                  AND (@Reg IS NULL OR p.Reg = @Reg)
                  AND ISNULL(p.Activo, '') <> 'N';
                """;

            await using var padronCmd = new SqlCommand(updatePadronSql, connection, transaction);
            padronCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            padronCmd.Parameters.AddWithValue("@Tienda", tienda);
            padronCmd.Parameters.AddWithValue("@Reg", regParameter);
            await padronCmd.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static Movimiento MapMovimiento(SqlDataReader r) => new()
    {
        MovimientoId = r.GetInt32(0),
        Recibo       = r.IsDBNull(1)  ? null : r.GetString(1),
        Fecha        = r.IsDBNull(2)  ? null : r.GetDateTime(2),
        Op           = r.IsDBNull(3)  ? null : r.GetString(3),
        DNI          = r.IsDBNull(4)  ? null : r.GetString(4),
        Afiliado     = r.IsDBNull(5)  ? null : r.GetString(5),
        Concepto     = r.IsDBNull(6)  ? null : r.GetString(6),
        Codigo       = r.IsDBNull(7)  ? null : r.GetString(7),
        Obs          = r.IsDBNull(8)  ? null : r.GetString(8),
        MontoS       = r.IsDBNull(9)  ? null : r.GetDecimal(9),
        MontoD       = r.IsDBNull(10) ? null : r.GetDecimal(10),
        TC           = r.IsDBNull(11) ? null : r.GetDecimal(11),
        Soles        = r.IsDBNull(12) ? null : r.GetDecimal(12),
        Moneda       = r.IsDBNull(13) ? null : r.GetString(13),
        Grupo        = r.IsDBNull(14) ? null : r.GetString(14),
        Reg          = r.IsDBNull(15) ? null : r.GetInt32(15),
        Piso         = r.IsDBNull(16) ? null : r.GetString(16),
        FInicio      = r.IsDBNull(17) ? null : r.GetDateTime(17),
        FFinal       = r.IsDBNull(18) ? null : r.GetDateTime(18),
        Usuario      = r.IsDBNull(19) ? null : r.GetString(19),
        Estado       = r.GetBoolean(20),
        FechaCreacion = r.GetDateTime(21),
    };

    public async Task<IReadOnlyList<EstadoCuentaLinea>> ObtenerEstadoCuentaAsync(
        int empresaId,
        string tienda,
        int reg,
        string grupo,
        CancellationToken cancellationToken = default)
    {
        // Cuatro bloques: cargos heredados de CtaCte, cargos generados por el sistema web
        // (cuotas), pagos (recibos válidos) y descuentos. Antes todos los movimientos Op='I' se
        // listaban como "PAGO RECIBIDO", con lo que las cuotas por cobrar y los recibos anulados
        // aparecían como si fueran abonos.
        //
        // Un descuento rebaja el importe de la cuota. Aquí la cuota sale con lo que se generó y
        // el descuento como abono aparte, como el memorándum de FoxPro: el saldo es el mismo y
        // el cliente ve por qué paga menos.
        var sql = $"""
            -- Cargos heredados de CTA_CTE (Op='E')
            SELECT
                'E'                                                                AS Op,
                cc.Puesto                                                          AS Tienda,
                LTRIM(RTRIM(cc.Recibo))                                            AS Recibo,
                CASE WHEN @Grupo = 'ALQUILER' THEN cc.FechaVen1 ELSE cc.Hasta END AS Fecha,
                LTRIM(RTRIM(cc.Concepto)) +
                    CASE WHEN @Grupo = 'ALQUILER'
                              AND cc.FInicio IS NOT NULL AND cc.FFinal IS NOT NULL
                         THEN '  (' + FORMAT(cc.FInicio,'dd/MM/yyyy') + '-' + FORMAT(cc.FFinal,'dd/MM/yyyy') + ')'
                         ELSE '' END                                               AS Concepto,
                TRY_CAST(cc.Mes AS INT)                                            AS Mes,
                cc.Anno                                                            AS Anno,
                ISNULL(cc.MontoD, 0)                                               AS Monto,
                cc.Moneda,
                cc.Piso,
                cc.FInicio,
                cc.FFinal
            FROM dbo.CtaCte cc
            WHERE cc.EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(cc.Puesto)) = @Tienda
              AND (@Reg <= 0 OR cc.Reg = @Reg)
              AND UPPER(LTRIM(RTRIM(cc.Grupo))) = @Grupo
              -- El mismo cargo puede estar en CtaCte y como cuota: se muestra una sola vez.
              AND NOT EXISTS (
                    SELECT 1 FROM dbo.Movimiento mc
                    WHERE mc.EmpresaId = cc.EmpresaId
                      AND LTRIM(RTRIM(mc.Codigo)) = LTRIM(RTRIM(cc.Puesto))
                      AND mc.Reg   = cc.Reg
                      AND mc.Op    = 'I'
                      AND mc.Serie IS NULL
                      AND mc.Mes   IS NOT NULL
                      AND UPPER(LTRIM(RTRIM(ISNULL(mc.Grupo,'')))) = UPPER(LTRIM(RTRIM(ISNULL(cc.Grupo,''))))
                      AND mc.Anno  = cc.Anno
                      AND TRY_CAST(mc.Mes AS int) = TRY_CAST(cc.Mes AS int))

            UNION ALL

            -- Cargos generados por el sistema web: cuotas mensuales (Op='E')
            SELECT
                'E'                                          AS Op,
                m.Codigo                                     AS Tienda,
                m.Recibo,
                ISNULL(m.FInicio, m.Fecha)                   AS Fecha,
                LTRIM(RTRIM(ISNULL(m.Concepto, 'CUOTA'))) +
                    ' (' + ISNULL(LTRIM(RTRIM(m.Mes)), '') + '/' +
                    ISNULL(CAST(m.Anno AS varchar(4)), '') + ')' AS Concepto,
                TRY_CAST(m.Mes AS INT)                       AS Mes,
                m.Anno                                       AS Anno,
                {string.Format(SqlMontoCuota, "m")}
                    + ISNULL((SELECT SUM(dc.Descuento) FROM dbo.DescuentoCuota dc
                              WHERE dc.EmpresaId = m.EmpresaId
                                AND dc.CuotaId   = m.MovimientoId
                                AND dc.Anulado   = 0), 0) AS Monto,
                m.Moneda,
                m.Piso,
                m.FInicio,
                m.FFinal
            FROM dbo.Movimiento m
            WHERE m.EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(m.Codigo)) = @Tienda
              AND (@Reg <= 0 OR m.Reg = @Reg)
              AND UPPER(LTRIM(RTRIM(m.Grupo))) = @Grupo
              AND m.Op = 'I'
              AND m.Serie IS NULL
              AND m.Mes   IS NOT NULL

            UNION ALL

            -- Descuentos por inicio de contrato (abono, Op='S')
            SELECT
                'S'                                          AS Op,
                m.Codigo                                     AS Tienda,
                NULL                                         AS Recibo,
                -- FechaRegistro está en UTC; el Perú no cambia de hora (UTC−5).
                CAST(SWITCHOFFSET(TODATETIMEOFFSET(dc.FechaRegistro, '+00:00'), '-05:00') AS date) AS Fecha,
                N'DESCUENTO INICIO DE CONTRATO (' + ISNULL(LTRIM(RTRIM(m.Mes)), '') + '/' +
                    ISNULL(CAST(m.Anno AS varchar(4)), '') + ')' AS Concepto,
                TRY_CAST(m.Mes AS INT)                       AS Mes,
                m.Anno                                       AS Anno,
                dc.Descuento                                 AS Monto,
                m.Moneda,
                m.Piso,
                m.FInicio,
                m.FFinal
            FROM dbo.DescuentoCuota dc
            JOIN dbo.Movimiento m
              ON m.MovimientoId = dc.CuotaId
             AND m.EmpresaId    = dc.EmpresaId
            WHERE dc.EmpresaId = @EmpresaId
              AND dc.Anulado   = 0
              AND LTRIM(RTRIM(m.Codigo)) = @Tienda
              AND (@Reg <= 0 OR m.Reg = @Reg)
              AND UPPER(LTRIM(RTRIM(m.Grupo))) = @Grupo

            UNION ALL

            -- Pagos: solo recibos válidos (no anulados)
            SELECT
                'S'                                          AS Op,
                m.Codigo                                     AS Tienda,
                m.Recibo,
                m.Fecha,
                'PAGO RECIBIDO'                              AS Concepto,
                TRY_CAST(m.Mes AS INT)                       AS Mes,
                m.Anno                                       AS Anno,
                ISNULL(m.MontoS, ISNULL(m.MontoD, 0))        AS Monto,
                m.Moneda,
                m.Piso,
                m.FInicio,
                m.FFinal
            FROM dbo.Movimiento m
            WHERE m.EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(m.Codigo)) = @Tienda
              AND (@Reg <= 0 OR m.Reg = @Reg)
              AND UPPER(LTRIM(RTRIM(m.Grupo))) = @Grupo
              AND m.Op = 'I'
              AND m.Serie IS NOT NULL
              AND ISNULL(m.Estado, 0) = 1
              AND m.FechaAnu IS NULL
            ORDER BY Fecha ASC, Op DESC;
            """;

        var items = new List<EstadoCuentaLinea>();

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await EsquemaDescuentos.AsegurarAsync(connection, cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Tienda", tienda.Trim());
        command.Parameters.AddWithValue("@Reg", reg);
        command.Parameters.AddWithValue("@Grupo", grupo.ToUpperInvariant().Trim());

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new EstadoCuentaLinea
            {
                Op        = reader.GetString(0),
                Tienda    = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                Recibo    = reader.IsDBNull(2) ? null : reader.GetString(2),
                Fecha     = reader.IsDBNull(3) ? null : reader.GetDateTime(3),
                Concepto  = reader.IsDBNull(4) ? null : reader.GetString(4),
                Mes       = reader.IsDBNull(5) ? null : reader.GetInt32(5),
                Anno      = reader.IsDBNull(6) ? null : reader.GetInt32(6),
                Monto     = reader.GetDecimal(7),
                Moneda    = reader.IsDBNull(8) ? null : reader.GetString(8),
                Piso      = reader.IsDBNull(9) ? null : reader.GetString(9),
                FInicio   = reader.IsDBNull(10) ? null : reader.GetDateTime(10),
                FFinal    = reader.IsDBNull(11) ? null : reader.GetDateTime(11),
            });
        }

        return items;
    }

    public async Task<IReadOnlyList<EstadoCuentaLinea>> ObtenerEstadoCuentaPorDniAsync(
        int empresaId,
        string dni,
        string tienda,
        string grupo,
        bool soloTienda,
        bool incluirAnulados,
        CancellationToken cancellationToken = default)
    {
        // Equivalente FoxPro "Ver Alquileres" (grupo=ALQUILER) y "Ver Deudas del Cliente" (grupo=MANTENIMIENTO).
        //
        // FoxPro filtraba cada tabla por el DNI del registro. La web no guarda el DNI en la mayoría
        // de las cuotas ni en los cargos que genera, y al filtrar Movimiento por DNI las cuotas que
        // sí lo llevan salían como cobros y los recibos anulados sumaban como pagos. Ahora se buscan
        // primero los contratos del cliente (por el DNI del padrón, de sus cargos o de sus recibos) y
        // de ellos se leen, igual que en el estado de cuenta por tienda, los cargos, las cuotas, los
        // descuentos y los recibos válidos.
        //   - JOIN Padron en Puesto+Reg para excluir los contratos ya cancelados y los activo='N' (como FoxPro).
        //     «Cancelado» sale de las cuotas del concepto que se mira (SqlBanderas), no de la marca guardada: una
        //     marca vieja escondía la deuda de un contrato con cuotas por cobrar. Antes, además, mantenimiento
        //     miraba la marca de alquiler: con la marca calculada, el contrato que ya pagó todo su alquiler
        //     desaparecería de «Ver deudas del cliente» aunque debiera mantenimiento.
        //   - ALQUILER: Fecha=FechaVen1, Concepto con el rango de fechas.
        //   - MANTENIMIENTO: Fecha=Hasta.
        //   - Con incluirAnulados los recibos anulados vuelven con Op='A': se ven, pero no suman.
        var banderaDelGrupo = grupo.Trim().Equals("MANTENIMIENTO", StringComparison.OrdinalIgnoreCase)
            ? SqlBanderas.Mantenimiento("p")
            : SqlBanderas.Alquiler("p");
        var sql = $"""
            WITH Claves AS (
                SELECT LTRIM(RTRIM(p.Puesto)) AS Puesto, p.Reg
                FROM dbo.PadronActivo p
                WHERE p.EmpresaId = @EmpresaId AND LTRIM(RTRIM(p.DNI)) = @Dni
                UNION
                SELECT LTRIM(RTRIM(cc.Puesto)), cc.Reg
                FROM dbo.CtaCte cc
                WHERE cc.EmpresaId = @EmpresaId AND LTRIM(RTRIM(cc.DNI)) = @Dni
                UNION
                SELECT LTRIM(RTRIM(m.Codigo)), m.Reg
                FROM dbo.Movimiento m
                WHERE m.EmpresaId = @EmpresaId AND LTRIM(RTRIM(m.DNI)) = @Dni AND m.Op = 'I'
            ),
            Contratos AS (
                SELECT DISTINCT k.Puesto, k.Reg
                FROM Claves k
                JOIN dbo.PadronActivo p
                  ON p.EmpresaId = @EmpresaId
                 AND LTRIM(RTRIM(p.Puesto)) = k.Puesto
                 AND p.Reg = k.Reg
                WHERE (@SoloTienda = 0 OR k.Puesto = @Tienda)
                  AND ISNULL(UPPER(LTRIM(RTRIM({banderaDelGrupo}))), '') <> 'CANCELADO'
                  AND (p.Activo IS NULL OR UPPER(LTRIM(RTRIM(p.Activo))) <> 'N')
            )
            -- Cargos de CTA_CTE (Op='E'); los que tienen cuota se muestran desde la cuota
            SELECT
                'E'                                                                    AS Op,
                cc.Puesto                                                              AS Tienda,
                LTRIM(RTRIM(cc.Recibo))                                                AS Recibo,
                CASE WHEN @Grupo = 'ALQUILER' THEN cc.FechaVen1 ELSE cc.Hasta END     AS Fecha,
                LTRIM(RTRIM(cc.Concepto)) +
                    CASE WHEN @Grupo = 'ALQUILER'
                              AND cc.FInicio IS NOT NULL AND cc.FFinal IS NOT NULL
                         THEN '  (' + FORMAT(cc.FInicio,'dd/MM/yyyy') + '-' + FORMAT(cc.FFinal,'dd/MM/yyyy') + ')'
                         ELSE '' END                                                   AS Concepto,
                TRY_CAST(cc.Mes AS INT)                                                AS Mes,
                cc.Anno                                                                AS Anno,
                ISNULL(cc.MontoD, 0)                                                   AS Monto,
                cc.Moneda,
                cc.Piso,
                cc.FInicio,
                cc.FFinal
            FROM dbo.CtaCte cc
            JOIN Contratos c ON c.Puesto = LTRIM(RTRIM(cc.Puesto)) AND c.Reg = cc.Reg
            WHERE cc.EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(cc.Grupo))) = @Grupo
              AND NOT EXISTS (
                    SELECT 1 FROM dbo.Movimiento mc
                    WHERE mc.EmpresaId = cc.EmpresaId
                      AND LTRIM(RTRIM(mc.Codigo)) = LTRIM(RTRIM(cc.Puesto))
                      AND mc.Reg   = cc.Reg
                      AND mc.Op    = 'I'
                      AND mc.Serie IS NULL
                      AND mc.Mes   IS NOT NULL
                      AND UPPER(LTRIM(RTRIM(ISNULL(mc.Grupo,'')))) = UPPER(LTRIM(RTRIM(ISNULL(cc.Grupo,''))))
                      AND mc.Anno  = cc.Anno
                      AND TRY_CAST(mc.Mes AS int) = TRY_CAST(cc.Mes AS int))

            UNION ALL

            -- Cuotas generadas por el sistema web (Op='E'), con el importe con que se generaron
            SELECT
                'E'                                          AS Op,
                m.Codigo                                     AS Tienda,
                m.Recibo,
                ISNULL(m.FInicio, m.Fecha)                   AS Fecha,
                LTRIM(RTRIM(ISNULL(m.Concepto, 'CUOTA'))) +
                    ' (' + ISNULL(LTRIM(RTRIM(m.Mes)), '') + '/' +
                    ISNULL(CAST(m.Anno AS varchar(4)), '') + ')' AS Concepto,
                TRY_CAST(m.Mes AS INT)                       AS Mes,
                m.Anno                                       AS Anno,
                {string.Format(SqlMontoCuota, "m")}
                    + ISNULL((SELECT SUM(dc.Descuento) FROM dbo.DescuentoCuota dc
                              WHERE dc.EmpresaId = m.EmpresaId
                                AND dc.CuotaId   = m.MovimientoId
                                AND dc.Anulado   = 0), 0) AS Monto,
                m.Moneda,
                m.Piso,
                m.FInicio,
                m.FFinal
            FROM dbo.Movimiento m
            JOIN Contratos c ON c.Puesto = LTRIM(RTRIM(m.Codigo)) AND c.Reg = m.Reg
            WHERE m.EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(m.Grupo))) = @Grupo
              AND m.Op = 'I'
              AND m.Serie IS NULL
              AND m.Mes   IS NOT NULL

            UNION ALL

            -- Descuentos por inicio de contrato (abono, Op='S')
            SELECT
                'S'                                          AS Op,
                m.Codigo                                     AS Tienda,
                NULL                                         AS Recibo,
                CAST(SWITCHOFFSET(TODATETIMEOFFSET(dc.FechaRegistro, '+00:00'), '-05:00') AS date) AS Fecha,
                N'DESCUENTO INICIO DE CONTRATO (' + ISNULL(LTRIM(RTRIM(m.Mes)), '') + '/' +
                    ISNULL(CAST(m.Anno AS varchar(4)), '') + ')' AS Concepto,
                TRY_CAST(m.Mes AS INT)                       AS Mes,
                m.Anno                                       AS Anno,
                dc.Descuento                                 AS Monto,
                m.Moneda,
                m.Piso,
                m.FInicio,
                m.FFinal
            FROM dbo.DescuentoCuota dc
            JOIN dbo.Movimiento m
              ON m.MovimientoId = dc.CuotaId
             AND m.EmpresaId    = dc.EmpresaId
            JOIN Contratos c ON c.Puesto = LTRIM(RTRIM(m.Codigo)) AND c.Reg = m.Reg
            WHERE dc.EmpresaId = @EmpresaId
              AND dc.Anulado   = 0
              AND UPPER(LTRIM(RTRIM(m.Grupo))) = @Grupo

            UNION ALL

            -- Recibos (Op='S'); los anulados solo si se piden, con Op='A'
            SELECT
                CASE WHEN ISNULL(m.Estado, 0) = 1 AND m.FechaAnu IS NULL
                          AND UPPER(LTRIM(RTRIM(ISNULL(m.Concepto, '')))) <> 'ANULADO'
                     THEN 'S' ELSE 'A' END                   AS Op,
                m.Codigo                                     AS Tienda,
                m.Recibo,
                m.Fecha,
                LTRIM(RTRIM(m.Concepto))                     AS Concepto,
                NULL                                         AS Mes,
                NULL                                         AS Anno,
                ISNULL(m.MontoS, ISNULL(m.MontoD, 0))        AS Monto,
                m.Moneda,
                m.Piso,
                m.FInicio,
                m.FFinal
            FROM dbo.Movimiento m
            JOIN Contratos c ON c.Puesto = LTRIM(RTRIM(m.Codigo)) AND c.Reg = m.Reg
            WHERE m.EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(m.Grupo))) = @Grupo
              AND m.Op = 'I'
              AND NOT (m.Serie IS NULL AND m.Mes IS NOT NULL)
              AND (@IncluirAnulados = 1
                   OR (ISNULL(m.Estado, 0) = 1 AND m.FechaAnu IS NULL
                       AND UPPER(LTRIM(RTRIM(ISNULL(m.Concepto, '')))) <> 'ANULADO'))

            ORDER BY Tienda ASC, Fecha ASC, Op DESC;
            """;

        var items = new List<EstadoCuentaLinea>();

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await EsquemaDescuentos.AsegurarAsync(connection, cancellationToken);

        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 60 };
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Dni", dni.Trim());
        command.Parameters.AddWithValue("@Tienda", string.IsNullOrWhiteSpace(tienda) ? string.Empty : tienda.Trim());
        command.Parameters.AddWithValue("@Grupo", grupo.ToUpperInvariant().Trim());
        command.Parameters.AddWithValue("@SoloTienda", soloTienda ? 1 : 0);
        command.Parameters.AddWithValue("@IncluirAnulados", incluirAnulados ? 1 : 0);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new EstadoCuentaLinea
            {
                Op        = reader.GetString(0),
                Tienda    = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                Recibo    = reader.IsDBNull(2) ? null : reader.GetString(2),
                Fecha     = reader.IsDBNull(3) ? null : reader.GetDateTime(3),
                Concepto  = reader.IsDBNull(4) ? null : reader.GetString(4),
                Mes       = reader.IsDBNull(5) ? null : reader.GetInt32(5),
                Anno      = reader.IsDBNull(6) ? null : reader.GetInt32(6),
                Monto     = reader.GetDecimal(7),
                Moneda    = reader.IsDBNull(8) ? null : reader.GetString(8),
                Piso      = reader.IsDBNull(9) ? null : reader.GetString(9),
                FInicio   = reader.IsDBNull(10) ? null : reader.GetDateTime(10),
                FFinal    = reader.IsDBNull(11) ? null : reader.GetDateTime(11),
            });
        }

        return items;
    }

    public async Task<(string? DniPrincipal, string? NombrePrincipal, List<(string Dni, string? Nombre)> Otros)>
        ObtenerDnisTiendaAsync(int empresaId, string tienda, CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        // 1. DNI principal del Padron
        string? dniPrincipal = null;
        string? nombrePrincipal = null;

        const string sqlPadron = """
            SELECT TOP 1 DNI, Nombre
            FROM dbo.PadronActivo
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(Puesto)) = @Tienda
              AND DNI IS NOT NULL
              AND LTRIM(RTRIM(DNI)) <> ''
            ORDER BY CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(Situacion, '')))) = 'FUTURO' THEN 1 ELSE 0 END, PadronId DESC;
            """;

        await using (var cmd = new SqlCommand(sqlPadron, connection))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@Tienda", tienda.Trim());
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            if (await r.ReadAsync(cancellationToken))
            {
                dniPrincipal    = r.IsDBNull(0) ? null : r.GetString(0).Trim();
                nombrePrincipal = r.IsDBNull(1) ? null : r.GetString(1).Trim();
            }
        }

        // 2. DNIs usados en cobros anteriores para esta tienda
        var otros = new List<(string Dni, string? Nombre)>();

        const string sqlMov = """
            SELECT m.DNI, MAX(m.Afiliado) AS Nombre
            FROM dbo.Movimiento m
            WHERE m.EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(m.Codigo)) = @Tienda
              AND m.DNI IS NOT NULL
              AND LTRIM(RTRIM(m.DNI)) <> ''
            GROUP BY m.DNI;
            """;

        await using (var cmd = new SqlCommand(sqlMov, connection))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@Tienda", tienda.Trim());
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                var dni  = r.GetString(0).Trim();
                var nombre = r.IsDBNull(1) ? null : r.GetString(1).Trim();
                // Excluir si coincide con el principal (ya se muestra arriba)
                if (!string.Equals(dni, dniPrincipal, StringComparison.OrdinalIgnoreCase))
                    otros.Add((dni, nombre));
            }
        }

        return (dniPrincipal, nombrePrincipal, otros);
    }

    public async Task<SobreData> ObtenerSobreAsync(
        int empresaId,
        string tienda,
        int reg,
        bool incluirAnulados,
        CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        // 1. Datos del Padrón para la tienda + reg
        string? dni = null, ruc = null, representanteLegal = null, moneda = null;
        DateTime? fechaInicio = null, fechaFin = null;
        decimal? pagoMensual = null, numeroMeses = null;

        const string padronSql = """
            SELECT TOP 1
                p.Dni, p.Ruc, p.RepresentanteLegal,
                p.FechaInicio, p.FechaFin, p.Moneda, p.PagoMensual, p.NumeroMeses
            FROM dbo.PadronActivo p
            WHERE p.EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(p.Puesto)) = @Tienda
              AND p.Reg = @Reg;
            """;

        await using (var cmd = new SqlCommand(padronSql, connection))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@Tienda", tienda.Trim());
            cmd.Parameters.AddWithValue("@Reg", reg);
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            if (await r.ReadAsync(cancellationToken))
            {
                dni                = r.IsDBNull(0) ? null : r.GetString(0).Trim();
                ruc                = r.IsDBNull(1) ? null : r.GetString(1).Trim();
                representanteLegal = r.IsDBNull(2) ? null : r.GetString(2).Trim();
                fechaInicio        = r.IsDBNull(3) ? null : r.GetDateTime(3);
                fechaFin           = r.IsDBNull(4) ? null : r.GetDateTime(4);
                moneda             = r.IsDBNull(5) ? null : r.GetString(5).Trim();
                pagoMensual        = r.IsDBNull(6) ? null : r.GetDecimal(6);
                numeroMeses        = r.IsDBNull(7) ? null : r.GetDecimal(7);
            }
        }

        // 2. Cobros de Movimiento (FoxPro: SELECT * FROM movim WHERE CODIGO=tienda AND REG=reg AND GRUPO="ALQUILER").
        // En FoxPro movim solo tenía recibos; en la web las cuotas también están en Movimiento (sin Serie), así que
        // hay que pedir Serie: sin ella el sobre listaba las cuotas por cobrar como cobros y sumaba el contrato entero.
        // Anulado es lo mismo que en la Caja (antes miraba Concepto = 'ANULADO', que la anulación ya no escribe).
        var cobrosSql = $"""
            SELECT
                'S'                                             AS Op,
                m.Codigo                                        AS Tienda,
                m.Recibo,
                m.Fecha,
                LTRIM(RTRIM(ISNULL(m.Concepto, '')))            AS Concepto,
                NULL                                            AS Mes,
                NULL                                            AS Anno,
                {SqlMontos.ReciboEnSuMoneda("m")}               AS Monto,
                m.Moneda,
                m.Piso,
                m.FInicio,
                m.FFinal,
                {SqlMontos.ReciboAnulado("m")}                  AS Anulado
            FROM dbo.Movimiento m
            WHERE m.EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(m.Codigo)) = @Tienda
              AND m.Reg = @Reg
              AND UPPER(LTRIM(RTRIM(m.Grupo))) = 'ALQUILER'
              AND UPPER(LTRIM(RTRIM(m.Op))) = 'I'
              AND m.Serie IS NOT NULL
              AND (@IncluirAnulados = 1 OR {SqlMontos.ReciboAnulado("m")} = 0)
            ORDER BY m.Fecha ASC, m.MovimientoId ASC;
            """;

        var cobros = new List<EstadoCuentaLinea>();
        await using (var cmd = new SqlCommand(cobrosSql, connection))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@Tienda", tienda.Trim());
            cmd.Parameters.AddWithValue("@Reg", reg);
            cmd.Parameters.AddWithValue("@IncluirAnulados", incluirAnulados ? 1 : 0);
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                cobros.Add(new EstadoCuentaLinea
                {
                    Op       = r.GetString(0),
                    Tienda   = r.IsDBNull(1) ? string.Empty : r.GetString(1),
                    Recibo   = r.IsDBNull(2) ? null : r.GetString(2),
                    Fecha    = r.IsDBNull(3) ? null : r.GetDateTime(3),
                    Concepto = r.IsDBNull(4) ? null : r.GetString(4),
                    Mes      = null,
                    Anno     = null,
                    Monto    = r.GetDecimal(7),
                    Moneda   = r.IsDBNull(8) ? null : r.GetString(8),
                    Piso     = r.IsDBNull(9) ? null : r.GetString(9),
                    FInicio  = r.IsDBNull(10) ? null : r.GetDateTime(10),
                    FFinal   = r.IsDBNull(11) ? null : r.GetDateTime(11),
                    Anulado  = r.GetInt32(12) == 1,
                });
            }
        }

        return new SobreData
        {
            Dni                = dni,
            Ruc                = ruc,
            RepresentanteLegal = representanteLegal,
            FechaInicio        = fechaInicio,
            FechaFin           = fechaFin,
            Moneda             = moneda,
            PagoMensual        = pagoMensual,
            NumeroMeses        = numeroMeses,
            Cobros             = cobros,
        };
    }

    public async Task<IReadOnlyList<HistorialCobranzaItem>> ObtenerHistorialAsync(
        int empresaId,
        string? tienda,
        string? piso,
        string? busqueda,
        string? grupo,
        DateTime? fechaDesde,
        DateTime? fechaHasta,
        string? tipoOp = "I",
        string? usuario = null,
        bool incluirAnulados = false,
        string? control = null,
        CancellationToken cancellationToken = default)
    {
        var op = string.IsNullOrWhiteSpace(tipoOp) ? "I" : tipoOp.Trim().ToUpperInvariant();

        // Control de Cobranza: revisados son los que tienen fecha de control (FoxPro miraba hora_con).
        var filtroControl = (control ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "marcados"  => "\n              AND m.FechaCon IS NOT NULL",
            "sinmarcar" => "\n              AND m.FechaCon IS NULL",
            _           => string.Empty,
        };

        // Un recibo anulado no cuenta. Como el historial no lo filtraba, el Detalle de Ingresos
        // sumaba como ingreso plata que ya se habia anulado, y no cuadraba con Movimiento de Caja.
        // Anulado es lo mismo que en la Caja (Estado = 0 o con fecha de anulacion). Solo la
        // pantalla de Anulacion de Recibos y el Control de Cobranza los piden expresamente.
        var filtroAnulados = incluirAnulados ? string.Empty : $"\n              AND {SqlMontos.ReciboAnulado("m")} = 0";
        // Importes de caja por recibo con la regla unica de ingresos (SqlMontos): las pantallas suman
        // estas columnas y no rehacen la regla (antes cada una decidia la moneda a su manera, I-01).
        const string esRecibo = "UPPER(LTRIM(RTRIM(m.Op))) = 'I' AND m.Serie IS NOT NULL";

        var sql = $"""
            SELECT
                m.MovimientoId,
                m.Recibo,
                m.Fecha,
                LTRIM(RTRIM(ISNULL(m.Codigo, '')))    AS Tienda,
                LTRIM(RTRIM(ISNULL(m.Afiliado, '')))  AS Inquilino,
                LTRIM(RTRIM(ISNULL(m.DNI, '')))        AS Dni,
                LTRIM(RTRIM(ISNULL(m.Concepto, '')))  AS Concepto,
                LTRIM(RTRIM(ISNULL(m.Grupo, '')))     AS Grupo,
                {SqlMontos.ReciboEnSuMoneda("m")}     AS Monto,
                m.Moneda,
                LTRIM(RTRIM(ISNULL(m.Piso, '')))      AS Piso,
                m.Usuario,
                CAST(1 - {SqlMontos.ReciboAnulado("m")} AS bit) AS Estado,
                m.Reg,
                m.FechaCon,
                NULLIF(LTRIM(RTRIM(m.HoraCon)), '') AS HoraCon,
                COALESCE(NULLIF(m.T_C, 0), NULLIF(m.TC, 0)) AS TipoCambio,
                ISNULL(m.Soles, 0)                          AS Soles,
                NULLIF(LTRIM(RTRIM(m.Neg)), '')             AS Neg,
                CASE WHEN {esRecibo} THEN {SqlMontos.IngresoSoles("m")} ELSE 0 END           AS IngresoSoles,
                CASE WHEN {esRecibo} THEN {SqlMontos.IngresoDolares("m")} ELSE 0 END         AS IngresoDolares,
                CASE WHEN {esRecibo} THEN {SqlMontos.DolaresCobradosEnSoles("m")} ELSE 0 END AS DolaresEnSoles
            FROM dbo.Movimiento m
            WHERE m.EmpresaId    = @EmpresaId
              AND UPPER(LTRIM(RTRIM(m.Op))) = @TipoOp
              AND (@Tienda     IS NULL OR LTRIM(RTRIM(m.Codigo)) = @Tienda)
              AND (@Piso       IS NULL OR LTRIM(RTRIM(m.Piso))   = @Piso)
              AND (@Grupo      IS NULL OR UPPER(LTRIM(RTRIM(m.Grupo))) = @Grupo)
              AND (@Busqueda   IS NULL OR
                   LTRIM(RTRIM(m.DNI))      LIKE '%' + @Busqueda + '%' OR
                   LTRIM(RTRIM(m.Afiliado)) LIKE '%' + @Busqueda + '%')
              AND (@FechaDesde IS NULL OR m.Fecha >= @FechaDesde)
              AND (@FechaHasta IS NULL OR m.Fecha <= @FechaHasta)
              AND (@Usuario    IS NULL OR LTRIM(RTRIM(m.Usuario)) = @Usuario)
              -- Excluir cuotas generadas (Deuda Alquiler / Gastos Mant.): son cargos, no cobros.
              -- Se identifican por Mes informado y sin Serie (los recibos siempre llevan Serie).
              AND NOT (m.Serie IS NULL AND m.Mes IS NOT NULL){filtroAnulados}{filtroControl}
            ORDER BY m.Fecha DESC, m.MovimientoId DESC;
            """;

        var items = new List<HistorialCobranzaItem>();
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId",  empresaId);
        command.Parameters.AddWithValue("@TipoOp",     op);
        command.Parameters.AddWithValue("@Tienda",     string.IsNullOrWhiteSpace(tienda)   ? DBNull.Value : (object)tienda.Trim());
        command.Parameters.AddWithValue("@Piso",       string.IsNullOrWhiteSpace(piso)     ? DBNull.Value : (object)piso.Trim());
        command.Parameters.AddWithValue("@Busqueda",   string.IsNullOrWhiteSpace(busqueda) ? DBNull.Value : (object)busqueda.Trim());
        command.Parameters.AddWithValue("@Grupo",      string.IsNullOrWhiteSpace(grupo)    ? DBNull.Value : (object)grupo.ToUpperInvariant().Trim());
        command.Parameters.AddWithValue("@FechaDesde", fechaDesde.HasValue ? (object)fechaDesde.Value : DBNull.Value);
        command.Parameters.AddWithValue("@FechaHasta", fechaHasta.HasValue ? (object)fechaHasta.Value.Date.AddDays(1).AddTicks(-1) : DBNull.Value);
        command.Parameters.AddWithValue("@Usuario",    string.IsNullOrWhiteSpace(usuario)  ? DBNull.Value : (object)usuario.Trim());

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new HistorialCobranzaItem
            {
                MovimientoId = reader.GetInt32(0),
                Recibo       = reader.IsDBNull(1)  ? null : reader.GetString(1).Trim(),
                Fecha        = reader.IsDBNull(2)  ? null : reader.GetDateTime(2),
                Tienda       = reader.IsDBNull(3)  ? null : reader.GetString(3),
                Inquilino    = reader.IsDBNull(4)  ? null : reader.GetString(4),
                Dni          = reader.IsDBNull(5)  ? null : reader.GetString(5),
                Concepto     = reader.IsDBNull(6)  ? null : reader.GetString(6),
                Grupo        = reader.IsDBNull(7)  ? null : reader.GetString(7),
                Monto        = reader.GetDecimal(8),
                Moneda       = reader.IsDBNull(9)  ? null : reader.GetString(9).Trim(),
                Piso         = reader.IsDBNull(10) ? null : reader.GetString(10),
                Usuario      = reader.IsDBNull(11) ? null : reader.GetString(11),
                Estado       = !reader.IsDBNull(12) && reader.GetBoolean(12),
                Reg          = reader.IsDBNull(13) ? null : reader.GetInt32(13),
                FechaCon     = reader.IsDBNull(14) ? null : reader.GetDateTime(14),
                HoraCon      = reader.IsDBNull(15) ? null : reader.GetString(15),
                TipoCambio   = reader.IsDBNull(16) ? null : reader.GetDecimal(16),
                Soles        = reader.GetDecimal(17),
                Neg          = reader.IsDBNull(18) ? null : reader.GetString(18),
                IngresoSoles   = reader.GetDecimal(19),
                IngresoDolares = reader.GetDecimal(20),
                DolaresEnSoles = reader.GetDecimal(21),
            });
        }
        return items;
    }

    public async Task<int> MarcarControlAsync(
        int empresaId,
        IReadOnlyList<int> movimientoIds,
        bool marcar,
        CancellationToken cancellationToken = default)
    {
        if (movimientoIds.Count == 0) return 0;

        var nombres = string.Join(',', movimientoIds.Select((_, i) => $"@Id{i}"));

        // FoxPro ponía date() y time() de la PC de la galería. El servidor de base de datos está
        // en UTC, así que la marca se pasa a la hora de Lima (UTC−5, sin horario de verano).
        // Solo recibos (no cuotas). Marcar no toca los que ya tienen marca: conservan su hora.
        var sql = marcar
            ? $"""
                DECLARE @Ahora datetimeoffset = SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00');
                UPDATE dbo.Movimiento
                SET FechaCon = CAST(@Ahora AS date),
                    HoraCon  = CONVERT(varchar(8), CAST(@Ahora AS time), 108)
                WHERE EmpresaId = @EmpresaId
                  AND MovimientoId IN ({nombres})
                  AND UPPER(LTRIM(RTRIM(Op))) = 'I'
                  AND NOT (Serie IS NULL AND Mes IS NOT NULL)
                  AND FechaCon IS NULL
                  AND NULLIF(LTRIM(RTRIM(HoraCon)), '') IS NULL;
                """
            : $"""
                UPDATE dbo.Movimiento
                SET FechaCon = NULL,
                    HoraCon  = NULL
                WHERE EmpresaId = @EmpresaId
                  AND MovimientoId IN ({nombres})
                  AND UPPER(LTRIM(RTRIM(Op))) = 'I'
                  AND NOT (Serie IS NULL AND Mes IS NOT NULL)
                  AND (FechaCon IS NOT NULL OR NULLIF(LTRIM(RTRIM(HoraCon)), '') IS NOT NULL);
                """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 60 };
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        for (var i = 0; i < movimientoIds.Count; i++)
            command.Parameters.AddWithValue($"@Id{i}", movimientoIds[i]);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Tiendas con deuda pendiente (botón DEUDORES del FoxPro Cuenta Corriente).
    /// <para>La deuda tiene dos orígenes que no se solapan:</para>
    /// <para>· Cargos heredados de <c>dbo.CtaCte</c> ya vencidos, menos la parte de los cobros
    /// que no se aplicó a ninguna cuota.</para>
    /// <para>· Saldo de las cuotas generadas por el sistema web (<c>dbo.Movimiento</c> sin Serie),
    /// descontando los pagos parciales ya registrados.</para>
    /// <para>Antes solo se miraba CtaCte y se restaban todos los movimientos de ingreso
    /// (incluidas las cuotas), por lo que el alquiler impago del sistema web no aparecía.</para>
    /// </summary>
    public async Task<IReadOnlyList<DeudorItem>> ObtenerDeudoresAsync(
        int empresaId,
        string grupo,
        bool incluirPorVencer,
        CancellationToken cancellationToken = default)
    {
        // Solo lo vencido, como el botón DEUDORES de FoxPro (F_FINAL < DATE()). Antes las cuotas
        // se sumaban todas: una tienda con el cronograma generado aparecía debiendo meses del año
        // siguiente. Con incluirPorVencer se ve también lo generado que aún no vence.
        var filtroVencidoCargo = incluirPorVencer ? "" : $"  AND {SqlVencimiento.CargoVencido("cc")}\n";
        var filtroVencidoCuota = incluirPorVencer ? "" : $"  AND {SqlVencimiento.CuotaVencida("m")}\n";

        bool filtrarGrupo = !string.IsNullOrWhiteSpace(grupo);
        string grupoUp    = filtrarGrupo ? grupo.Trim().ToUpperInvariant() : string.Empty;

        var filtroGrupoCtaCte = filtrarGrupo ? "  AND UPPER(LTRIM(RTRIM(cc.Grupo))) = @Grupo\n" : "";
        var filtroGrupoMov    = filtrarGrupo ? "  AND UPPER(LTRIM(RTRIM(m.Grupo)))  = @Grupo\n" : "";

        var sql = $"""
            WITH Cargos AS (
                SELECT
                    LTRIM(RTRIM(cc.Puesto))                                            AS Puesto,
                    cc.Reg,
                    MAX(LTRIM(RTRIM(cc.Piso)))                                         AS Piso,
                    MAX(LTRIM(RTRIM(cc.Nombre)))                                       AS Nombre,
                    SUM(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(cc.Moneda,'MN')))) IN ('SOLES','MN','S/','PEN')
                             THEN ISNULL(cc.MontoD, 0) ELSE 0 END)                    AS DeudaSoles,
                    SUM(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(cc.Moneda,'MN')))) IN ('DOLARES','ME','DOLAR','USD')
                             THEN ISNULL(cc.MontoD, 0) ELSE 0 END)                    AS DeudaDolares
                FROM dbo.CtaCte cc
                WHERE cc.EmpresaId = @EmpresaId
            {filtroVencidoCargo}      -- La generación de mantenimiento del sistema web escribe el mismo cargo en
                  -- CtaCte y como cuota en Movimiento: se cuenta una sola vez (manda la cuota,
                  -- que es la que lleva el detalle de pagos).
                  AND NOT EXISTS (
                        SELECT 1 FROM dbo.Movimiento mc
                        WHERE mc.EmpresaId = cc.EmpresaId
                          AND LTRIM(RTRIM(mc.Codigo)) = LTRIM(RTRIM(cc.Puesto))
                          AND mc.Reg   = cc.Reg
                          AND mc.Op    = 'I'
                          AND mc.Serie IS NULL
                          AND mc.Mes   IS NOT NULL
                          AND UPPER(LTRIM(RTRIM(ISNULL(mc.Grupo,'')))) = UPPER(LTRIM(RTRIM(ISNULL(cc.Grupo,''))))
                          AND mc.Anno  = cc.Anno
                          AND TRY_CAST(mc.Mes AS int) = TRY_CAST(cc.Mes AS int))
            {filtroGrupoCtaCte}    GROUP BY LTRIM(RTRIM(cc.Puesto)), cc.Reg
            ),
            PagosLibres AS (
                -- Parte de cada recibo que no se aplicó a una cuota: es lo que amortiza los
                -- cargos antiguos de CtaCte. Lo aplicado a cuotas ya está neteado en su saldo.
                SELECT
                    LTRIM(RTRIM(m.Codigo)) AS Puesto,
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
                  AND m.Op = 'I'
                  AND m.Serie IS NOT NULL
                  AND ISNULL(m.Estado, 0) = 1
            {filtroGrupoMov}    GROUP BY LTRIM(RTRIM(m.Codigo)), m.Reg
            ),
            Cuotas AS (
                SELECT x.Puesto, x.Reg,
                       SUM(CASE WHEN x.EsSoles = 1 THEN x.Saldo ELSE 0 END) AS CuotaSoles,
                       SUM(CASE WHEN x.EsSoles = 0 THEN x.Saldo ELSE 0 END) AS CuotaDolares
                FROM (
                    SELECT LTRIM(RTRIM(m.Codigo)) AS Puesto,
                           m.Reg,
                           CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(m.Moneda,'SOLES')))) IN ('SOLES','MN','S/','PEN')
                                THEN 1 ELSE 0 END AS EsSoles,
                           {string.Format(SqlMontoCuota, "m")} - ISNULL(p.Pagado, 0) AS Saldo
                    FROM dbo.Movimiento m
                    OUTER APPLY (
                        SELECT SUM(pc.Monto) AS Pagado
                        FROM dbo.PagoCuota pc
                        WHERE pc.EmpresaId = m.EmpresaId AND pc.CuotaId = m.MovimientoId AND pc.Anulado = 0
                    ) p
                    WHERE m.EmpresaId = @EmpresaId
                      AND m.Op = 'I'
                      AND m.Serie IS NULL
                      AND m.Mes   IS NOT NULL
                      AND m.Recibo IS NULL
                      AND ISNULL(m.Estado, 0) = 0
            {filtroGrupoMov}{filtroVencidoCuota}    ) x
                GROUP BY x.Puesto, x.Reg
            ),
            Claves AS (
                SELECT Puesto, Reg FROM Cargos
                UNION
                SELECT Puesto, Reg FROM Cuotas
            )
            SELECT
                k.Puesto,
                ISNULL(NULLIF(c.Piso, ''), ISNULL(pad.PisoTexto, ''))                       AS Piso,
                ISNULL(NULLIF(LTRIM(RTRIM(inq.Nombre)), ''),
                       ISNULL(NULLIF(c.Nombre, ''), pad.Nombre))                            AS Nombre,
                -- Un saldo a favor en una moneda (pago adelantado) no es deuda: sin acotarlo, la
                -- fila salía con soles negativos y restaba del total de la lista.
                CASE WHEN ISNULL(c.DeudaSoles, 0) - ISNULL(pl.PagoSoles, 0) + ISNULL(q.CuotaSoles, 0) > 0
                     THEN ISNULL(c.DeudaSoles, 0) - ISNULL(pl.PagoSoles, 0) + ISNULL(q.CuotaSoles, 0)
                     ELSE 0 END AS Soles,
                CASE WHEN ISNULL(c.DeudaDolares, 0) - ISNULL(pl.PagoDolares, 0) + ISNULL(q.CuotaDolares, 0) > 0
                     THEN ISNULL(c.DeudaDolares, 0) - ISNULL(pl.PagoDolares, 0) + ISNULL(q.CuotaDolares, 0)
                     ELSE 0 END AS Dolares
            FROM Claves k
            JOIN dbo.PadronActivo pad
              ON pad.EmpresaId = @EmpresaId
             AND LTRIM(RTRIM(pad.Puesto)) = k.Puesto
             AND pad.Reg = k.Reg
             AND ISNULL(pad.Activo, 'S') <> 'N'
            LEFT JOIN dbo.Inquilino inq ON inq.InquilinoId = pad.InquilinoId
            LEFT JOIN Cargos      c  ON c.Puesto  = k.Puesto AND c.Reg  = k.Reg
            LEFT JOIN Cuotas      q  ON q.Puesto  = k.Puesto AND q.Reg  = k.Reg
            LEFT JOIN PagosLibres pl ON pl.Puesto = k.Puesto AND pl.Reg = k.Reg
            WHERE (ISNULL(c.DeudaSoles,   0) - ISNULL(pl.PagoSoles,   0) + ISNULL(q.CuotaSoles,   0)) > 0
               OR (ISNULL(c.DeudaDolares, 0) - ISNULL(pl.PagoDolares, 0) + ISNULL(q.CuotaDolares, 0)) > 0
            ORDER BY k.Puesto;
            """;

        var items = new List<DeudorItem>();
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await AsegurarPagoCuotaAsync(connection, null, cancellationToken);
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 120 };
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        if (filtrarGrupo)
            command.Parameters.AddWithValue("@Grupo", grupoUp);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new DeudorItem
            {
                Puesto   = reader.GetString(0),
                Piso     = reader.IsDBNull(1) ? null : reader.GetString(1),
                Nombre   = reader.IsDBNull(2) ? null : reader.GetString(2),
                Soles    = reader.GetDecimal(3),
                Dolares  = reader.GetDecimal(4),
            });
        }
        return items;
    }

    /// <summary>
    /// Dos anulaciones del mismo recibo a la vez: SQL Server puede elegir una como víctima de un bloqueo mutuo (1205) y
    /// eso salía como error 500 (B-66 del CODIGO 123). Se reintenta una vez: casi siempre la otra ya lo anuló y la
    /// respuesta es «ya se encuentra anulado». Si vuelve a pasar, un mensaje claro en vez del error.
    /// </summary>
    public async Task<AnulacionRecibo> AnularReciboAsync(
        int empresaId,
        int usuarioId,
        string recibo,
        string usuario,
        string? motivo,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await AnularReciboUnaVezAsync(empresaId, usuarioId, recibo, usuario, motivo, cancellationToken);
        }
        catch (SqlException ex) when (ex.Number == 1205)
        {
            await Task.Delay(Random.Shared.Next(50, 200), cancellationToken);
        }

        try
        {
            return await AnularReciboUnaVezAsync(empresaId, usuarioId, recibo, usuario, motivo, cancellationToken);
        }
        catch (SqlException ex) when (ex.Number == 1205)
        {
            throw new InvalidOperationException(
                $"Otra persona está anulando el recibo {recibo} en este momento. Revise si ya quedó anulado antes de intentarlo otra vez.");
        }
    }

    private async Task<AnulacionRecibo> AnularReciboUnaVezAsync(
        int empresaId,
        int usuarioId,
        string recibo,
        string usuario,
        string? motivo,
        CancellationToken cancellationToken)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        // El registro de la anulación (migración 039) se asegura fuera de la transacción.
        await EsquemaFase2.AsegurarAsync(connection, cancellationToken);
        await using var transaction = connection.BeginTransaction();

        try
        {
            // 1. Obtener el movimiento
            const string selectSql = """
                SELECT TOP 1 MovimientoId, Recibo, Fecha, Op, DNI, Afiliado, Concepto, Codigo,
                       Obs, MontoS, MontoD, TC, Soles, Moneda, Grupo, Reg, Piso,
                       FInicio, FFinal, Usuario, Estado, FechaCreacion
                FROM dbo.Movimiento WITH (UPDLOCK, ROWLOCK)
                WHERE EmpresaId = @EmpresaId AND LTRIM(RTRIM(Recibo)) = @Recibo
                  -- AN-1: un gasto (op E) guarda el número de la factura del proveedor: no se confunde con un recibo.
                  AND UPPER(LTRIM(RTRIM(ISNULL(Op, '')))) <> 'E'
                ORDER BY CASE WHEN Serie IS NOT NULL THEN 0 ELSE 1 END, MovimientoId;
                """;

            await using var selectCmd = new SqlCommand(selectSql, connection, transaction);
            selectCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            selectCmd.Parameters.AddWithValue("@Recibo", recibo.Trim());

            Movimiento? mov = null;
            await using (var reader = await selectCmd.ExecuteReaderAsync(cancellationToken))
            {
                if (await reader.ReadAsync(cancellationToken))
                    mov = MapMovimiento(reader);
            }

            if (mov is null)
                throw new InvalidOperationException($"No se encontró el recibo '{recibo}'.");

            if (!mov.Estado)
                throw new InvalidOperationException($"El recibo '{recibo}' ya se encuentra anulado.");

            // 2. Marcar como anulado (con la fecha de Lima: el reporte de anulados filtra por ella)
            var updateSql = $"""
                UPDATE dbo.Movimiento
                SET Estado   = 0,
                    FechaAnu = {HoraPeru.SqlHoy}
                WHERE EmpresaId = @EmpresaId AND MovimientoId = @MovimientoId AND Estado = 1;
                """;

            await using var updateCmd = new SqlCommand(updateSql, connection, transaction);
            updateCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            updateCmd.Parameters.AddWithValue("@MovimientoId", mov.MovimientoId);
            // Dos anulaciones a la vez: la segunda ya no encuentra el recibo vigente. Antes seguía igual, respondía 200 y
            // volvía a revertir la Situación Actual (B-14 del CODIGO 123).
            if (await updateCmd.ExecuteNonQueryAsync(cancellationToken) == 0)
                throw new InvalidOperationException($"El recibo '{recibo}' ya se encuentra anulado.");

            // 2b. Qué cuotas había pagado este recibo, antes de anular sus pagos: va al registro de la anulación.
            await AsegurarPagoCuotaAsync(connection, transaction, cancellationToken);
            var cuotasDelRecibo = await LeerCuotasDeReciboAsync(
                connection, transaction, empresaId, mov.MovimientoId, soloVigentes: true, cancellationToken);

            // 2c. Deshacer la aplicación del cobro sobre las cuotas: se anulan sus
            //     asignaciones y vuelven a quedar pendientes las cuotas que recuperan saldo
            //     (antes la cuota seguía marcada como pagada tras anular el recibo).
            int pagosAnulados;
            await using (var pagosCmd = new SqlCommand($"""
                UPDATE dbo.PagoCuota
                SET Anulado = 1, FechaAnu = {HoraPeru.SqlAhora}
                WHERE EmpresaId = @EmpresaId AND ReciboId = @ReciboId AND Anulado = 0;
                """, connection, transaction))
            {
                pagosCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                pagosCmd.Parameters.AddWithValue("@ReciboId", mov.MovimientoId);
                pagosAnulados = await pagosCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            // Cuenta solo las cuotas que estaban CERRADAS: una que ya estaba a medias sigue pendiente y no se «reabre».
            var revertirCuotasSql = $"""
                DECLARE @afectadas TABLE (EstabaCerrada bit);
                UPDATE m
                SET m.Estado = 0, m.Recibo = NULL, m.FechaMod = GETDATE()
                OUTPUT deleted.Estado INTO @afectadas
                FROM dbo.Movimiento m
                WHERE m.EmpresaId = @EmpresaId
                  AND m.Serie IS NULL
                  AND m.Mes   IS NOT NULL
                  -- La cuota lleva estampado el ultimo recibo que la toco. Si la pago
                  -- entre dos recibos y se anula el primero, el estampado es el del otro
                  -- y la cuota no se reabria: quedaba con saldo pero marcada como pagada,
                  -- y el cobro siguiente la ignoraba en silencio (dinero que no se podia
                  -- cobrar). Por eso se reabre tambien por lo que este recibo aplico.
                  AND (LTRIM(RTRIM(ISNULL(m.Recibo, ''))) = @Recibo
                       OR m.MovimientoId IN (SELECT pc.CuotaId
                                             FROM dbo.PagoCuota pc
                                             WHERE pc.EmpresaId = @EmpresaId
                                               AND pc.ReciboId  = @ReciboId))
                  AND ({string.Format(SqlMontoCuota, "m")}
                       - ISNULL((SELECT SUM(pc.Monto) FROM dbo.PagoCuota pc
                                 WHERE pc.EmpresaId = m.EmpresaId
                                   AND pc.CuotaId   = m.MovimientoId
                                   AND pc.Anulado   = 0), 0)) > 0.005;

                SELECT COUNT(*) FROM @afectadas WHERE EstabaCerrada = 1;
                """;

            int cuotasReabiertas;
            await using (var revCuotasCmd = new SqlCommand(revertirCuotasSql, connection, transaction))
            {
                revCuotasCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                revCuotasCmd.Parameters.AddWithValue("@ReciboId", mov.MovimientoId);
                revCuotasCmd.Parameters.AddWithValue("@Recibo", recibo.Trim());
                cuotasReabiertas = Convert.ToInt32(await revCuotasCmd.ExecuteScalarAsync(cancellationToken));
            }

            // 3. Revertir SituacionActual solo para cobros (Op='I')
            if (string.Equals(mov.Op, "I", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(mov.Codigo))
            {
                var grupoUp = mov.Grupo?.ToUpperInvariant().Trim() ?? string.Empty;

                if (grupoUp == "ALQUILER")
                {
                    // Lo mismo que sumó el cobro (ActualizarSituacionActualAsync): dólares a ACuenta y su equivalente en
                    // soles a SaldoSoles. Antes solo se devolvía MontoD, así que anular un recibo en soles no reponía nada
                    // (B-15 del CODIGO 123).
                    var enDolares = Monedas.EsDolares(mov.Moneda);
                    var tc = mov.TC ?? 0m;
                    var montoD = enDolares ? mov.MontoD ?? 0m : 0m;
                    var montoSoles = mov.Soles is > 0m ? mov.Soles.Value
                        : !enDolares ? mov.MontoS ?? 0m
                        : tc > 0 ? (mov.MontoD ?? 0m) * tc
                        : mov.MontoD ?? 0m;
                    // El cobro si filtra por contrato, la reversión no lo hacía: anular un
                    // recibo le devolvía la deuda a TODOS los contratos de la tienda. Con una
                    // tienda renovada varias veces, anular 340 en un contrato le sumaba 340 de
                    // deuda inexistente a los otros, y la caja se los cobraba al inquilino.
                    const string revAlquiler = """
                        UPDATE dbo.SituacionActual
                        SET ACuenta      = ACuenta      - @MontoPago,
                            -- La misma cuenta que el cobro (TotalDolares − ACuenta): sumar el monto dejaba saldos que nunca
                            -- existieron cuando el contrato no tiene total en dólares.
                            SaldoDolares = CASE WHEN TotalDolares > 0 THEN TotalDolares - (ACuenta - @MontoPago) ELSE SaldoDolares END,
                            SaldoSoles   = CASE WHEN SaldoSoles IS NOT NULL THEN SaldoSoles + @MontoSoles ELSE NULL END,
                            R1 = CASE WHEN TotalDolares > 0
                                      THEN ROUND((ACuenta - @MontoPago) * Meses / TotalDolares, 4)
                                      ELSE 0 END,
                            R2 = Meses - CASE WHEN TotalDolares > 0
                                              THEN ROUND((ACuenta - @MontoPago) * Meses / TotalDolares, 4)
                                              ELSE 0 END
                        WHERE EmpresaId = @EmpresaId
                          AND Tienda    = @Tienda
                          AND (@Reg IS NULL OR Reg = @Reg);
                        """;

                    await using var revCmd = new SqlCommand(revAlquiler, connection, transaction);
                    revCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                    revCmd.Parameters.AddWithValue("@Tienda", mov.Codigo.Trim());
                    revCmd.Parameters.AddWithValue("@MontoPago", montoD);
                    revCmd.Parameters.AddWithValue("@MontoSoles", montoSoles);
                    // Sin Reg (recibos heredados) se mantiene el comportamiento anterior.
                    revCmd.Parameters.AddWithValue("@Reg", (object?)mov.Reg ?? DBNull.Value);
                    await revCmd.ExecuteNonQueryAsync(cancellationToken);
                }
                else if (grupoUp == "MANTENIMIENTO")
                {
                    var montoSoles = mov.Soles ?? mov.MontoS ?? 0m;
                    // Mismo caso que alquiler: el cobro filtra por contrato y la reversion no.
                    const string revMant = """
                        UPDATE dbo.SituacionActual
                        SET SaldoSoles = SaldoSoles + @MontoPago
                        WHERE EmpresaId = @EmpresaId
                          AND Tienda    = @Tienda
                          AND (@Reg IS NULL OR Reg = @Reg);
                        """;

                    await using var revCmd = new SqlCommand(revMant, connection, transaction);
                    revCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                    revCmd.Parameters.AddWithValue("@Tienda", mov.Codigo.Trim());
                    revCmd.Parameters.AddWithValue("@MontoPago", montoSoles);
                    revCmd.Parameters.AddWithValue("@Reg", (object?)mov.Reg ?? DBNull.Value);
                    await revCmd.ExecuteNonQueryAsync(cancellationToken);
                }

                // 4. La bandera guardada del padrón («Alquileres» / «Mantenimiento»): el cobro la pudo dejar en CANCELADO y,
                //    si con la anulación el contrato vuelve a deber, tiene que volver a PENDIENTE. Con cuotas la pantalla la
                //    calcula sola, pero un contrato sin cuotas (o en dólares con Situación Actual) muestra la guardada: seguía
                //    diciendo CANCELADO con la deuda ya devuelta.
                await RestablecerBanderaTrasAnularAsync(connection, transaction, empresaId, mov, grupoUp, cancellationToken);
            }

            // 5. Quién, cuándo y por qué (la hora la pone la base, de Lima) y qué cuotas se reabrieron.
            var detalle = System.Text.Json.JsonSerializer.Serialize(new
            {
                cuotas = cuotasDelRecibo.Select(c => new { c.CuotaId, c.Mes, c.Anno, c.Moneda, c.Importe, c.Aplicado, c.OtrosPagos }),
            });
            await RegistrarAnulacionReciboAsync(
                connection, transaction, empresaId, usuarioId, usuario, motivo, mov, cuotasReabiertas, pagosAnulados, detalle, cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return new AnulacionRecibo(mov, cuotasReabiertas, pagosAnulados);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    /// <summary>
    /// Las cuotas a las que un recibo aplicó pagos (con lo que otros recibos vigentes le aplicaron a cada una). Con
    /// <paramref name="soloVigentes"/> solo los pagos que siguen en pie; sin él también los anulados, para contar la historia de un
    /// recibo ya anulado.
    /// </summary>
    private static async Task<List<CuotaDeRecibo>> LeerCuotasDeReciboAsync(
        SqlConnection connection,
        SqlTransaction? transaction,
        int empresaId,
        int reciboId,
        bool soloVigentes,
        CancellationToken cancellationToken)
    {
        var sql = $"""
            SELECT pc.CuotaId,
                   TRY_CAST(m.Mes AS int),
                   m.Anno,
                   m.Moneda,
                   CAST({string.Format(SqlMontoCuota, "m")} AS decimal(18,2)),
                   CAST(pc.Monto AS decimal(18,2)),
                   CAST(ISNULL((SELECT SUM(x.Monto) FROM dbo.PagoCuota x
                                WHERE x.EmpresaId = pc.EmpresaId AND x.CuotaId = pc.CuotaId
                                  AND x.ReciboId <> pc.ReciboId AND x.Anulado = 0), 0) AS decimal(18,2))
            FROM dbo.PagoCuota pc
            JOIN dbo.Movimiento m ON m.MovimientoId = pc.CuotaId AND m.EmpresaId = pc.EmpresaId
            WHERE pc.EmpresaId = @EmpresaId
              AND pc.ReciboId  = @ReciboId
              {(soloVigentes ? "AND pc.Anulado = 0" : string.Empty)}
            ORDER BY m.Anno, TRY_CAST(m.Mes AS int), pc.PagoCuotaId;
            """;

        var cuotas = new List<CuotaDeRecibo>();
        await using var cmd = new SqlCommand(sql, connection, transaction);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@ReciboId", reciboId);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await r.ReadAsync(cancellationToken))
        {
            cuotas.Add(new CuotaDeRecibo(
                r.GetInt32(0),
                r.IsDBNull(1) ? null : r.GetInt32(1),
                r.IsDBNull(2) ? null : r.GetInt32(2),
                Monedas.Normalizar(r.IsDBNull(3) ? null : r.GetString(3)),
                r.GetDecimal(4),
                r.GetDecimal(5),
                r.GetDecimal(6)));
        }

        return cuotas;
    }

    /// <summary>
    /// Después de anular un cobro de alquiler o de mantenimiento: si el contrato vuelve a deber algo, su bandera guardada deja de
    /// decir CANCELADO. La deuda se calcula igual que al cobrar (<see cref="ObtenerDeudaContratoAsync"/>): cuotas con saldo,
    /// cargos heredados y, en un contrato sin cuotas, lo que falta del total pactado.
    /// </summary>
    private static async Task RestablecerBanderaTrasAnularAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int empresaId,
        Movimiento mov,
        string grupo,
        CancellationToken cancellationToken)
    {
        var esAlquiler = grupo == "ALQUILER";
        if (!esAlquiler && grupo != "MANTENIMIENTO")
            return;

        var deuda = await ObtenerDeudaContratoAsync(
            connection, transaction, empresaId, mov.Codigo!.Trim(), mov.Reg ?? 0, grupo, esAlquiler,
            esAlquiler && Monedas.EsDolares(mov.Moneda), cancellationToken);
        if (deuda <= ToleranciaMonto)
            return;

        var columna = esAlquiler ? "CancelaAlquiler" : "CancelaMantenimiento";
        var sql = $"""
            UPDATE dbo.Padron
            SET {columna} = 'PENDIENTE'
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(Puesto)) = @Tienda
              AND (@Reg IS NULL OR Reg = @Reg)
              AND ISNULL(Activo, '') <> 'N'
              AND UPPER(LTRIM(RTRIM(ISNULL({columna}, '')))) = 'CANCELADO';
            """;

        await using var cmd = new SqlCommand(sql, connection, transaction);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Tienda", mov.Codigo!.Trim());
        cmd.Parameters.AddWithValue("@Reg", mov.Reg is > 0 ? (object)mov.Reg.Value : DBNull.Value);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Deja el registro de una anulación (cobro o egreso): quién, por qué y qué cuotas se reabrieron.</summary>
    private static async Task RegistrarAnulacionReciboAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int empresaId,
        int usuarioId,
        string? usuario,
        string? motivo,
        Movimiento mov,
        int cuotasReabiertas,
        int pagosAnulados,
        string? detalle,
        CancellationToken cancellationToken)
    {
        var enDolares = Monedas.EsDolares(mov.Moneda);
        var monto = enDolares ? (mov.MontoD is > 0m ? mov.MontoD.Value : mov.MontoS ?? 0m) : mov.MontoS ?? mov.MontoD ?? 0m;

        await using var cmd = new SqlCommand("""
            INSERT INTO dbo.ReciboAnulacion
                (EmpresaId, MovimientoId, Op, Recibo, Tienda, Reg, Grupo, Monto, Moneda, CuotasReabiertas, PagosAnulados, Motivo, Detalle, Usuario, UsuarioId)
            VALUES
                (@EmpresaId, @MovimientoId, @Op, @Recibo, @Tienda, @Reg, @Grupo, @Monto, @Moneda, @Cuotas, @Pagos, @Motivo, @Detalle, @Usuario, @UsuarioId);
            """, connection, transaction);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@MovimientoId", mov.MovimientoId);
        cmd.Parameters.AddWithValue("@Op", Recortar(string.IsNullOrWhiteSpace(mov.Op) ? "I" : mov.Op.Trim().ToUpperInvariant(), 5)!);
        cmd.Parameters.AddWithValue("@Recibo", Recortar(mov.Recibo?.Trim() ?? string.Empty, 30)!);
        cmd.Parameters.AddWithValue("@Tienda", (object?)Recortar(mov.Codigo?.Trim(), 40) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Reg", (object?)mov.Reg ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Grupo", (object?)Recortar(mov.Grupo?.Trim().ToUpperInvariant(), 30) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Monto", monto);
        cmd.Parameters.AddWithValue("@Moneda", enDolares ? Monedas.Dolares : Monedas.Soles);
        cmd.Parameters.AddWithValue("@Cuotas", cuotasReabiertas);
        cmd.Parameters.AddWithValue("@Pagos", pagosAnulados);
        cmd.Parameters.AddWithValue("@Motivo", (object?)Recortar(motivo, 400) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Detalle", (object?)detalle ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Usuario", (object?)Recortar(usuario, 100) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@UsuarioId", usuarioId > 0 ? (object)usuarioId : DBNull.Value);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string? Recortar(string? texto, int largo)
        => texto is null ? null : texto.Length <= largo ? texto : texto[..largo];

    public async Task<ResumenAnulacionRecibo?> ObtenerResumenAnulacionReciboAsync(
        int empresaId,
        string recibo,
        CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await AsegurarPagoCuotaAsync(connection, null, cancellationToken);

        // El mismo recibo que elegiría la anulación: con serie primero, y no la cuota que lleva su número.
        const string sql = """
            SELECT TOP 1 r.MovimientoId,
                   LTRIM(RTRIM(r.Recibo)),
                   UPPER(LTRIM(RTRIM(ISNULL(r.Op, 'I')))),
                   LTRIM(RTRIM(ISNULL(r.Codigo, ''))),
                   r.Reg,
                   UPPER(LTRIM(RTRIM(ISNULL(r.Grupo, '')))),
                   NULLIF(LTRIM(RTRIM(r.Afiliado)), ''),
                   r.Fecha,
                   r.MontoS,
                   r.MontoD,
                   r.Moneda,
                   r.Soles,
                   NULLIF(LTRIM(RTRIM(r.Usuario)), ''),
                   CAST(ISNULL(r.Estado, 0) AS bit),
                   r.FechaAnu
            FROM dbo.Movimiento r
            WHERE r.EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(r.Recibo)) = @Recibo
            ORDER BY CASE WHEN r.Serie IS NOT NULL THEN 0 ELSE 1 END, r.MovimientoId;
            """;

        int movimientoId;
        ResumenAnulacionRecibo? resumen;
        await using (var cmd = new SqlCommand(sql, connection))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@Recibo", recibo.Trim());
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            if (!await r.ReadAsync(cancellationToken))
                return null;

            var moneda = Monedas.Normalizar(r.IsDBNull(10) ? null : r.GetString(10));
            decimal? montoS = r.IsDBNull(8) ? null : r.GetDecimal(8);
            decimal? montoD = r.IsDBNull(9) ? null : r.GetDecimal(9);
            movimientoId = r.GetInt32(0);
            resumen = new ResumenAnulacionRecibo
            {
                MovimientoId = movimientoId,
                Recibo = r.GetString(1),
                Op = r.GetString(2),
                Tienda = r.GetString(3),
                Reg = r.IsDBNull(4) ? null : r.GetInt32(4),
                Grupo = r.GetString(5),
                Inquilino = r.IsDBNull(6) ? null : r.GetString(6),
                Fecha = r.IsDBNull(7) ? null : r.GetDateTime(7),
                Moneda = moneda,
                Monto = moneda == Monedas.Dolares ? (montoD is > 0m ? montoD.Value : montoS ?? 0m) : montoS ?? montoD ?? 0m,
                Soles = r.IsDBNull(11) ? null : r.GetDecimal(11),
                Cajero = r.IsDBNull(12) ? null : r.GetString(12),
                YaAnulado = !r.GetBoolean(13),
                FechaAnulacion = r.IsDBNull(14) ? null : r.GetDateTime(14),
            };
        }

        var cuotas = await LeerCuotasDeReciboAsync(connection, null, empresaId, movimientoId, soloVigentes: true, cancellationToken);
        return new ResumenAnulacionRecibo
        {
            MovimientoId = resumen.MovimientoId,
            Recibo = resumen.Recibo,
            Op = resumen.Op,
            Tienda = resumen.Tienda,
            Reg = resumen.Reg,
            Grupo = resumen.Grupo,
            Inquilino = resumen.Inquilino,
            Fecha = resumen.Fecha,
            Monto = resumen.Monto,
            Moneda = resumen.Moneda,
            Soles = resumen.Soles,
            Cajero = resumen.Cajero,
            YaAnulado = resumen.YaAnulado,
            FechaAnulacion = resumen.FechaAnulacion,
            Cuotas = cuotas,
        };
    }

    public async Task<IReadOnlyList<ReciboAnuladoContrato>> ObtenerRecibosAnuladosDeContratoAsync(
        int empresaId,
        string tienda,
        int? reg,
        CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await EsquemaFase2.AsegurarAsync(connection, cancellationToken);
        await AsegurarPagoCuotaAsync(connection, null, cancellationToken);

        // Los anulados de este contrato (de esa tienda y, con Reg, de ese Reg). La misma condición que el reporte de recibos anulados:
        // Serie para no confundirlos con las cuotas, y Estado = 0 o FechaAnu (los anulados viejos no tienen registro de quién).
        const string sql = """
            SELECT r.MovimientoId,
                   LTRIM(RTRIM(r.Recibo)),
                   UPPER(LTRIM(RTRIM(ISNULL(r.Op, 'I')))),
                   UPPER(LTRIM(RTRIM(ISNULL(r.Grupo, '')))),
                   NULLIF(LTRIM(RTRIM(r.Concepto)), ''),
                   r.Reg,
                   r.Fecha,
                   r.FechaAnu,
                   a.AnuladoEl,
                   a.AnuladoPor,
                   a.Motivo,
                   r.Moneda,
                   r.MontoS,
                   r.MontoD,
                   r.Soles,
                   NULLIF(LTRIM(RTRIM(r.Usuario)), ''),
                   a.CuotasReabiertas
            FROM dbo.Movimiento r
            OUTER APPLY (
                SELECT TOP 1 x.FechaRegistro AS AnuladoEl, x.Usuario AS AnuladoPor, x.Motivo AS Motivo, x.CuotasReabiertas AS CuotasReabiertas
                FROM dbo.ReciboAnulacion x
                WHERE x.EmpresaId = r.EmpresaId AND x.MovimientoId = r.MovimientoId
                ORDER BY x.ReciboAnulacionId DESC
            ) a
            WHERE r.EmpresaId = @EmpresaId
              AND r.Op = 'I'
              AND r.Serie IS NOT NULL
              AND LTRIM(RTRIM(r.Codigo)) = @Tienda
              AND (@Reg IS NULL OR r.Reg = @Reg)
              AND (r.FechaAnu IS NOT NULL OR ISNULL(r.Estado, 0) = 0)
            ORDER BY COALESCE(a.AnuladoEl, r.FechaAnu, r.Fecha) DESC, r.MovimientoId DESC;
            """;

        var lista = new List<ReciboAnuladoContrato>();
        var ids = new List<int>();
        await using (var cmd = new SqlCommand(sql, connection))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@Tienda", tienda.Trim());
            cmd.Parameters.AddWithValue("@Reg", reg is > 0 ? (object)reg.Value : DBNull.Value);
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                var moneda = Monedas.Normalizar(r.IsDBNull(11) ? null : r.GetString(11));
                decimal? montoS = r.IsDBNull(12) ? null : r.GetDecimal(12);
                decimal? montoD = r.IsDBNull(13) ? null : r.GetDecimal(13);
                ids.Add(r.GetInt32(0));
                lista.Add(new ReciboAnuladoContrato
                {
                    MovimientoId = r.GetInt32(0),
                    Recibo = r.IsDBNull(1) ? string.Empty : r.GetString(1),
                    Op = r.GetString(2),
                    Grupo = r.GetString(3),
                    Concepto = r.IsDBNull(4) ? null : r.GetString(4),
                    Reg = r.IsDBNull(5) ? null : r.GetInt32(5),
                    Fecha = r.IsDBNull(6) ? null : r.GetDateTime(6),
                    FechaAnulacion = r.IsDBNull(7) ? null : r.GetDateTime(7),
                    AnuladoEl = r.IsDBNull(8) ? null : r.GetDateTime(8),
                    AnuladoPor = r.IsDBNull(9) ? null : r.GetString(9),
                    Motivo = r.IsDBNull(10) ? null : r.GetString(10),
                    Moneda = moneda,
                    Monto = moneda == Monedas.Dolares ? (montoD is > 0m ? montoD.Value : montoS ?? 0m) : montoS ?? montoD ?? 0m,
                    Soles = r.IsDBNull(14) ? null : r.GetDecimal(14),
                    Cajero = r.IsDBNull(15) ? null : r.GetString(15),
                    CuotasReabiertas = r.IsDBNull(16) ? null : r.GetInt32(16),
                });
            }
        }

        if (lista.Count == 0)
            return lista;

        // Los meses que pagaba cada uno (con sus pagos anulados incluidos: es la historia del recibo).
        var meses = new Dictionary<int, List<(int Anno, int Mes)>>();
        await using (var cmd = new SqlCommand($"""
            SELECT pc.ReciboId, m.Anno, TRY_CAST(m.Mes AS int)
            FROM dbo.PagoCuota pc
            JOIN dbo.Movimiento m ON m.MovimientoId = pc.CuotaId AND m.EmpresaId = pc.EmpresaId
            WHERE pc.EmpresaId = @EmpresaId
              AND pc.ReciboId IN ({string.Join(",", ids)})
              AND TRY_CAST(m.Mes AS int) IS NOT NULL
              AND m.Anno IS NOT NULL;
            """, connection))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                var id = r.GetInt32(0);
                if (!meses.TryGetValue(id, out var l))
                    meses[id] = l = [];
                l.Add((r.GetInt32(1), r.GetInt32(2)));
            }
        }

        return lista.Select(x => !meses.TryGetValue(x.MovimientoId, out var l) || l.Count == 0
            ? x
            : new ReciboAnuladoContrato
            {
                MovimientoId = x.MovimientoId, Recibo = x.Recibo, Op = x.Op, Grupo = x.Grupo, Concepto = x.Concepto, Reg = x.Reg,
                Fecha = x.Fecha, FechaAnulacion = x.FechaAnulacion, AnuladoEl = x.AnuladoEl, AnuladoPor = x.AnuladoPor, Motivo = x.Motivo,
                Moneda = x.Moneda, Monto = x.Monto, Soles = x.Soles, Cajero = x.Cajero, CuotasReabiertas = x.CuotasReabiertas,
                Periodo = string.Join(", ", l.Distinct().OrderBy(p => p.Anno).ThenBy(p => p.Mes).Select(p => ReglasAnulacionRecibo.EtiquetaMesCompleto(p.Mes, p.Anno))),
            }).ToList();
    }

    // ── Reimpresión de recibos ───────────────────────────────────────────────

    /// <summary>
    /// Recibos de cobranza para reimprimir. Primero el número exacto; si no hay y se escribió solo
    /// el número (14), los recibos de cualquier serie con ese número (CO-00014, CM-00014).
    /// </summary>
    public async Task<IReadOnlyList<ReciboImpresion>> BuscarReciboImpresionAsync(
        int empresaId,
        string numero,
        CancellationToken cancellationToken = default)
    {
        var texto = numero.Trim();
        int? soloNumero = texto.All(char.IsDigit) && int.TryParse(texto, out var n) ? n : null;

        const string sql = """
            SELECT TOP 20
                   r.MovimientoId,
                   LTRIM(RTRIM(r.Recibo)),
                   r.Fecha,
                   r.FechaCreacion,
                   LTRIM(RTRIM(r.Codigo)),
                   NULLIF(LTRIM(RTRIM(r.Piso)), ''),
                   NULLIF(LTRIM(RTRIM(r.Afiliado)), ''),
                   COALESCE(NULLIF(LTRIM(RTRIM(r.DNI)), ''), NULLIF(LTRIM(RTRIM(p.DNI)), '')),
                   COALESCE(NULLIF(LTRIM(RTRIM(r.RUC)), ''), NULLIF(LTRIM(RTRIM(p.RUC)), '')),
                   COALESCE(NULLIF(LTRIM(RTRIM(r.RL)), ''), NULLIF(LTRIM(RTRIM(p.RepresentanteLegal)), '')),
                   UPPER(LTRIM(RTRIM(ISNULL(r.Grupo, '')))),
                   r.MontoS,
                   r.MontoD,
                   r.Moneda,
                   COALESCE(r.TC, r.T_C),
                   r.Soles,
                   NULLIF(LTRIM(RTRIM(r.Obs)), ''),
                   r.Reg,
                   COALESCE(r.FInicio, p.FechaInicio),
                   COALESCE(r.FFinal, p.FechaFin),
                   CAST(p.NumeroMeses AS int),
                   p.PagoMensual,
                   NULLIF(LTRIM(RTRIM(r.Usuario)), ''),
                   CAST(ISNULL(r.Estado, 0) AS bit),
                   r.FechaAnu,
                   (SELECT MAX(pc.Fecha) FROM dbo.PagoCuota pc
                    WHERE pc.EmpresaId = r.EmpresaId AND pc.ReciboId = r.MovimientoId),
                   NULLIF(LTRIM(RTRIM(r.Nota)), ''),
                   r.SaldoQueda
            FROM dbo.Movimiento r
            OUTER APPLY (
                SELECT TOP 1 x.DNI, x.RUC, x.RepresentanteLegal, x.FechaInicio, x.FechaFin, x.NumeroMeses, x.PagoMensual
                FROM dbo.Padron x
                WHERE x.EmpresaId = r.EmpresaId
                  AND x.Reg = r.Reg
                  AND LTRIM(RTRIM(x.Puesto)) = LTRIM(RTRIM(r.Codigo))
                ORDER BY x.BorradoLogico, x.PadronId DESC
            ) p
            WHERE r.EmpresaId = @EmpresaId
              AND r.Op = 'I'
              AND r.Serie IS NOT NULL
              AND (LTRIM(RTRIM(r.Recibo)) = @Recibo
                   OR (@Numero IS NOT NULL
                       AND TRY_CAST(SUBSTRING(LTRIM(RTRIM(r.Recibo)), CHARINDEX('-', LTRIM(RTRIM(r.Recibo))) + 1, 20) AS int) = @Numero))
            ORDER BY CASE WHEN LTRIM(RTRIM(r.Recibo)) = @Recibo THEN 0 ELSE 1 END, r.Fecha DESC, r.MovimientoId DESC;
            """;

        var recibos = new List<ReciboImpresion>();
        await using var conn = CreateConnection();
        await conn.OpenAsync(cancellationToken);
        await AsegurarPagoCuotaAsync(conn, null, cancellationToken);

        await using (var cmd = new SqlCommand(sql, conn))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@Recibo", texto);
            cmd.Parameters.AddWithValue("@Numero", (object?)soloNumero ?? DBNull.Value);
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                var moneda = Monedas.Normalizar(r.IsDBNull(13) ? null : r.GetString(13));
                decimal? montoS = r.IsDBNull(11) ? null : r.GetDecimal(11);
                decimal? montoD = r.IsDBNull(12) ? null : r.GetDecimal(12);
                recibos.Add(new ReciboImpresion
                {
                    MovimientoId   = r.GetInt32(0),
                    Recibo         = r.IsDBNull(1) ? string.Empty : r.GetString(1),
                    Fecha          = r.IsDBNull(2) ? null : r.GetDateTime(2),
                    // FechaCreacion la puso GETDATE() del servidor, que corre en UTC.
                    FechaHora      = r.IsDBNull(3) ? null : r.GetDateTime(3) + HoraPeru.Desfase,
                    Tienda         = r.IsDBNull(4) ? null : r.GetString(4),
                    Piso           = r.IsDBNull(5) ? null : r.GetString(5),
                    Inquilino      = r.IsDBNull(6) ? null : r.GetString(6),
                    Dni            = r.IsDBNull(7) ? null : r.GetString(7),
                    Ruc            = r.IsDBNull(8) ? null : r.GetString(8),
                    RepLegal       = r.IsDBNull(9) ? null : r.GetString(9),
                    Grupo          = r.IsDBNull(10) ? null : r.GetString(10),
                    Moneda         = moneda,
                    Monto          = moneda == Monedas.Dolares
                        ? (montoD is > 0 ? montoD.Value : montoS ?? 0m)
                        : montoS ?? montoD ?? 0m,
                    TipoCambio     = r.IsDBNull(14) ? null : r.GetDecimal(14),
                    Soles          = r.IsDBNull(15) ? null : r.GetDecimal(15),
                    Obs            = r.IsDBNull(16) ? null : r.GetString(16),
                    Reg            = r.IsDBNull(17) ? null : r.GetInt32(17),
                    FInicio        = r.IsDBNull(18) ? null : r.GetDateTime(18),
                    FFinal         = r.IsDBNull(19) ? null : r.GetDateTime(19),
                    NMeses         = r.IsDBNull(20) ? null : r.GetInt32(20),
                    PagoMensual    = r.IsDBNull(21) ? null : r.GetDecimal(21),
                    Usuario        = r.IsDBNull(22) ? null : r.GetString(22),
                    Anulado        = !r.GetBoolean(23),
                    FechaAnulacion = r.IsDBNull(24) ? null : r.GetDateTime(24),
                    FechaPago      = r.IsDBNull(25) ? null : r.GetDateTime(25),
                    Nota           = r.IsDBNull(26) ? null : r.GetString(26),
                    SaldoQueda     = r.IsDBNull(27) ? null : r.GetDecimal(27),
                });
            }
        }

        // Con el número exacto no se muestran los de otras series.
        if (recibos.Any(x => string.Equals(x.Recibo, texto, StringComparison.OrdinalIgnoreCase)))
        {
            recibos = recibos.Where(x => string.Equals(x.Recibo, texto, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        if (recibos.Count == 0)
        {
            return recibos;
        }

        // Meses que pagó cada recibo (sus cuotas) y la lectura del último: van en el recibo de
        // mantenimiento («Periodo» y «Lectura Hasta»). Se incluyen los pagos anulados para que un
        // recibo anulado se reimprima como fue.
        var ids = string.Join(",", recibos.Select(x => x.MovimientoId));
        var meses = new Dictionary<int, List<(int Mes, int Anno, DateTime? Hasta)>>();
        await using (var cmd = new SqlCommand($"""
            SELECT pc.ReciboId,
                   TRY_CAST(m.Mes AS int),
                   m.Anno,
                   (SELECT MAX(cc.Hasta) FROM dbo.CtaCte cc
                    WHERE cc.EmpresaId = m.EmpresaId
                      AND cc.Reg = m.Reg
                      AND LTRIM(RTRIM(cc.Puesto)) = LTRIM(RTRIM(m.Codigo))
                      AND cc.Anno = m.Anno
                      AND TRY_CAST(cc.Mes AS int) = TRY_CAST(m.Mes AS int))
            FROM dbo.PagoCuota pc
            JOIN dbo.Movimiento m ON m.MovimientoId = pc.CuotaId AND m.EmpresaId = pc.EmpresaId
            WHERE pc.EmpresaId = @EmpresaId
              AND pc.ReciboId IN ({ids})
              AND TRY_CAST(m.Mes AS int) IS NOT NULL
              AND m.Anno IS NOT NULL;
            """, conn))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                var id = r.GetInt32(0);
                if (!meses.TryGetValue(id, out var lista))
                {
                    meses[id] = lista = [];
                }
                lista.Add((r.GetInt32(1), r.GetInt32(2), r.IsDBNull(3) ? null : r.GetDateTime(3)));
            }
        }

        foreach (var recibo in recibos)
        {
            if (!meses.TryGetValue(recibo.MovimientoId, out var lista) || lista.Count == 0)
            {
                continue;
            }

            var ordenados = lista
                .GroupBy(x => (x.Anno, x.Mes))
                .Select(g => (g.Key.Anno, g.Key.Mes, Hasta: g.Max(x => x.Hasta)))
                .OrderBy(x => x.Anno).ThenBy(x => x.Mes)
                .ToList();
            recibo.Periodo = string.Join(", ", ordenados.Select(x => $"{NombresMes[x.Mes - 1]} {x.Anno}"));
            recibo.LecturaHasta = ordenados.Last().Hasta;
        }

        // P-03: qué pagó cada recibo, cuota por cuota (mes, concepto e importe), para las dos copias del recibo. Con los
        // pagos anulados, para que un recibo anulado se reimprima como fue.
        await using (var cmd = new SqlCommand($"""
            SELECT pc.ReciboId,
                   TRY_CAST(m.Mes AS int),
                   m.Anno,
                   UPPER(LTRIM(RTRIM(COALESCE(NULLIF(m.Concepto, ''), m.Grupo, '')))),
                   SUM(pc.Monto)
            FROM dbo.PagoCuota pc
            JOIN dbo.Movimiento m ON m.MovimientoId = pc.CuotaId AND m.EmpresaId = pc.EmpresaId
            WHERE pc.EmpresaId = @EmpresaId
              AND pc.ReciboId IN ({ids})
            GROUP BY pc.ReciboId, m.MovimientoId, TRY_CAST(m.Mes AS int), m.Anno, m.FInicio,
                     UPPER(LTRIM(RTRIM(COALESCE(NULLIF(m.Concepto, ''), m.Grupo, ''))))
            ORDER BY pc.ReciboId, m.Anno, TRY_CAST(m.Mes AS int), m.FInicio, m.MovimientoId;
            """, conn))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            var porId = recibos.ToDictionary(x => x.MovimientoId);
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                if (!porId.TryGetValue(r.GetInt32(0), out var recibo)) continue;
                recibo.Detalle.Add(new ReciboImpresionLinea(
                    r.IsDBNull(1) ? null : r.GetInt32(1),
                    r.IsDBNull(2) ? null : r.GetInt32(2),
                    r.IsDBNull(3) ? string.Empty : r.GetString(3),
                    r.IsDBNull(4) ? 0m : r.GetDecimal(4)));
            }
        }

        return recibos;
    }

    private static readonly string[] NombresMes =
    [
        "ENERO", "FEBRERO", "MARZO", "ABRIL", "MAYO", "JUNIO",
        "JULIO", "AGOSTO", "SETIEMBRE", "OCTUBRE", "NOVIEMBRE", "DICIEMBRE",
    ];
}
