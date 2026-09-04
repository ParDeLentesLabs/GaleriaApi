using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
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

    public async Task<(int MovimientoId, string Recibo, string Moneda, string? Afiliado)> RegistrarPagoAsync(
        int empresaId,
        string tienda,
        int reg,
        string grupo,
        decimal monto,
        string moneda,
        decimal tipoCambio,
        decimal montoSoles,
        string? obs,
        string? dni,
        string? afiliado,
        string? piso,
        DateTime? fInicio,
        DateTime? fFinal,
        DateTime? fechaMod,
        string usuario,
        IReadOnlyList<int>? deudaIds = null,
        CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var transaction = connection.BeginTransaction();

        try
        {
            // 1. Generar número de recibo correlativo para cobros
            bool esAlquiler = grupo.StartsWith("ALQ", StringComparison.OrdinalIgnoreCase);
            var prefix = esAlquiler ? "CO" : "CM";
            var recibo = await GenerarReciboAsync(connection, transaction, empresaId, prefix, cancellationToken);

            // 2. Datos del contrato desde Padron (RUC, Rep. Legal, Moneda, Nombre, DNI).
            //    Se prioriza el Reg indicado para no mezclar contratos de la misma tienda.
            string? ruc = null;
            string? rl = null;
            string? monedaContrato = null;
            string? nombreContrato = null;
            string? dniContrato = null;
            const string padronSql = """
                SELECT TOP 1 RUC, RepresentanteLegal, Moneda, Nombre, DNI
                FROM dbo.PadronActivo
                WHERE EmpresaId = @EmpresaId
                  AND LTRIM(RTRIM(Puesto)) = @Tienda
                  AND ISNULL(Activo,'') <> 'N'
                ORDER BY CASE WHEN @Reg IS NOT NULL AND Reg = @Reg THEN 0 ELSE 1 END, Reg DESC;
                """;
            await using (var padronCmd = new SqlCommand(padronSql, connection, transaction))
            {
                padronCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                padronCmd.Parameters.AddWithValue("@Tienda", tienda);
                padronCmd.Parameters.AddWithValue("@Reg", reg > 0 ? (object)reg : DBNull.Value);
                await using var pr = await padronCmd.ExecuteReaderAsync(cancellationToken);
                if (await pr.ReadAsync(cancellationToken))
                {
                    ruc            = pr.IsDBNull(0) ? null : pr.GetString(0);
                    rl             = pr.IsDBNull(1) ? null : pr.GetString(1);
                    monedaContrato = pr.IsDBNull(2) ? null : pr.GetString(2);
                    nombreContrato = pr.IsDBNull(3) ? null : pr.GetString(3);
                    dniContrato    = pr.IsDBNull(4) ? null : pr.GetString(4);
                }
            }

            // Regla de negocio (quien paga es el cliente; nosotros registramos):
            //  - ALQUILER se cobra en la moneda del contrato; MANTENIMIENTO siempre en soles.
            //    Lo que envíe el cliente HTTP no puede cambiar la moneda del contrato.
            //  - El nombre del recibo es el del inquilino registrado en el padrón.
            moneda = esAlquiler
                ? NormalizarMoneda(string.IsNullOrWhiteSpace(monedaContrato) ? moneda : monedaContrato)
                : "SOLES";
            if (!string.IsNullOrWhiteSpace(nombreContrato)) afiliado = nombreContrato.Trim();
            if (string.IsNullOrWhiteSpace(dni) && !string.IsNullOrWhiteSpace(dniContrato)) dni = dniContrato.Trim();

            // 3. Calcular Neg: "Neg" si el pago excede el saldo actual
            string? neg = null;
            const string saldoSql = """
                SELECT CASE WHEN @EsAlquiler = 1
                            THEN CASE WHEN ISNULL(TotalDolares, 0) > 0
                                      THEN ISNULL(SaldoDolares, 0)
                                      ELSE ISNULL(SaldoSoles, 0) END
                            ELSE ISNULL(SaldoSoles, 0)
                       END
                FROM dbo.SituacionActual
                WHERE EmpresaId = @EmpresaId AND Tienda = @Tienda
                  AND (@Reg IS NULL OR Reg = @Reg OR Reg IS NULL);
                """;
            await using (var saldoCmd = new SqlCommand(saldoSql, connection, transaction))
            {
                saldoCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                saldoCmd.Parameters.AddWithValue("@Tienda", tienda);
                saldoCmd.Parameters.AddWithValue("@Reg", reg > 0 ? (object)reg : DBNull.Value);
                saldoCmd.Parameters.AddWithValue("@EsAlquiler", esAlquiler ? 1 : 0);
                var saldoObj = await saldoCmd.ExecuteScalarAsync(cancellationToken);
                if (saldoObj is decimal saldoActual && monto > saldoActual)
                    neg = "Neg";
            }

            // 4. Determinar montos por campo
            bool esSoles = string.Equals(moneda, "SOLES", StringComparison.OrdinalIgnoreCase);
            bool esDolares = string.Equals(moneda, "DOLARES", StringComparison.OrdinalIgnoreCase);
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
                     RUC, RL, CCodigo, Serie, Neg,
                     Estado, FechaCreacion)
                VALUES
                    (@EmpresaId, @Recibo, CAST(GETDATE() AS date), 'I', @DNI, @Afiliado, @Concepto, @Codigo, @Obs,
                     @MontoS, @MontoD, @TC, @TC, @Soles, @Moneda, @Grupo, @Reg, @Piso,
                     @FInicio, @FFinal, @FechaMod, @Usuario,
                     @RUC, @RL, @CCodigo, @Serie, @Neg,
                     1, GETDATE());
                SELECT CAST(SCOPE_IDENTITY() AS int);
                """;

            await using var insertCmd = new SqlCommand(insertSql, connection, transaction);
            insertCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            insertCmd.Parameters.AddWithValue("@Recibo", recibo);
            insertCmd.Parameters.AddWithValue("@DNI", (object?)dni ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@Afiliado", (object?)afiliado ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@Concepto", esAlquiler ? "ALQUILER" : "MANTENIMIENTO");
            insertCmd.Parameters.AddWithValue("@Codigo", tienda);
            insertCmd.Parameters.AddWithValue("@Obs", (object?)obs ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@MontoS", (object?)montoS ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@MontoD", (object?)montoD ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@TC", (object?)tc ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("@Soles", (object?)soles ?? DBNull.Value);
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

            var movimientoId = (int)(await insertCmd.ExecuteScalarAsync(cancellationToken))!;

            // 6. Marcar filas de deuda con el recibo generado (si se indicaron IDs).
            //    Debe ir ANTES de actualizar SituacionActual/Padron: la evaluación de
            //    CANCELADO busca cuotas con Recibo IS NULL; si se marcaran después, el
            //    contrato quedaría PENDIENTE aunque se haya pagado todo (contratos en soles
            //    no tienen el fallback por TotalDolares).
            if (deudaIds is { Count: > 0 })
            {
                var ids = string.Join(",", deudaIds);
                var markSql = $"""
                    UPDATE dbo.Movimiento
                    SET Recibo = @Recibo, Estado = 1, FechaMod = GETDATE()
                    WHERE MovimientoId IN ({ids})
                      AND EmpresaId = @EmpresaId
                      AND Recibo IS NULL
                      AND Estado = 0;
                    """;
                await using var markCmd = new SqlCommand(markSql, connection, transaction);
                markCmd.Parameters.AddWithValue("@Recibo", recibo);
                markCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                await markCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            // 6b. MANTENIMIENTO: marcar automáticamente todas las deudas pendientes del registro
            if (string.Equals(grupo, "MANTENIMIENTO", StringComparison.OrdinalIgnoreCase))
            {
                const string autoMarkMantSql = """
                    UPDATE dbo.Movimiento
                    SET Recibo = @Recibo, Estado = 1, FechaMod = GETDATE()
                    WHERE EmpresaId = @EmpresaId
                      AND Codigo    = @Tienda
                      AND Reg       = @Reg
                      AND Grupo     = 'MANTENIMIENTO'
                      AND Op        = 'I'
                      AND Recibo IS NULL
                      AND ISNULL(Estado,0) = 0;
                    """;
                await using var autoMarkCmd = new SqlCommand(autoMarkMantSql, connection, transaction);
                autoMarkCmd.Parameters.AddWithValue("@Recibo", recibo);
                autoMarkCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                autoMarkCmd.Parameters.AddWithValue("@Tienda", tienda);
                autoMarkCmd.Parameters.AddWithValue("@Reg", reg);
                await autoMarkCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            // 7. UPDATE SituacionActual + flags CANCELADO en Padron (con las cuotas ya marcadas)
            await ActualizarSituacionActualAsync(connection, transaction, empresaId, tienda, reg, grupo, monto, moneda, tipoCambio, montoSoles, cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return (movimientoId, recibo, moneda, afiliado);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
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
        const string sql = """
            SELECT TOP 1 MovimientoId, Recibo, Fecha, Op, DNI, Afiliado, Concepto, Codigo,
                   Obs, MontoS, MontoD, TC, Soles, Moneda, Grupo, Reg, Piso,
                   FInicio, FFinal, Usuario, Estado, FechaCreacion
            FROM dbo.Movimiento
            WHERE EmpresaId = @EmpresaId AND Recibo = @Recibo;
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Recibo", recibo);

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
                FechaCreacion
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
        CancellationToken cancellationToken = default)
    {
        var grupoNormalizado = string.IsNullOrWhiteSpace(grupo) ? string.Empty : grupo.Trim().ToUpperInvariant();
        var seriePrefix = ResolveEgresoCajaSerie(grupoNormalizado);

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var transaction = connection.BeginTransaction();

        try
        {
            var reciboFinal = string.IsNullOrWhiteSpace(recibo)
                ? await GenerarReciboEgresoCajaAsync(connection, transaction, empresaId, seriePrefix, cancellationToken)
                : recibo.Trim().ToUpperInvariant();

            int? existingId = null;
            const string checkSql = """
                SELECT TOP 1 MovimientoId
                FROM dbo.Movimiento
                WHERE EmpresaId = @EmpresaId
                  AND UPPER(LTRIM(RTRIM(Recibo))) = UPPER(@Recibo)
                  AND UPPER(LTRIM(RTRIM(Op))) = 'EC';
                """;

            await using (var checkCmd = new SqlCommand(checkSql, connection, transaction))
            {
                checkCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                checkCmd.Parameters.AddWithValue("@Recibo", reciboFinal);
                var scalar = await checkCmd.ExecuteScalarAsync(cancellationToken);
                if (scalar != null && scalar != DBNull.Value)
                    existingId = Convert.ToInt32(scalar);
            }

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
                        FechaAnu    = NULL
                    WHERE MovimientoId = @MovimientoId;
                    """;

                await using var updateCmd = new SqlCommand(updateSql, connection, transaction);
                updateCmd.Parameters.AddWithValue("@MovimientoId", existingId.Value);
                AddEgresoCajaParams(updateCmd, fecha, codigo, ccodigo, dni, afiliado, concepto, grupoNormalizado, monto, moneda, reg, obs, usuario, seriePrefix);
                await updateCmd.ExecuteNonQueryAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return (existingId.Value, reciboFinal);
            }

            const string insertSql = """
                INSERT INTO dbo.Movimiento
                    (EmpresaId, Recibo, Fecha, Op, Codigo, CCodigo, DNI, Afiliado, Concepto, Grupo,
                     MontoS, MontoD, Moneda, Reg, Obs, Serie, Usuario, Estado, FechaCreacion, FechaMod)
                VALUES
                    (@EmpresaId, @Recibo, @Fecha, 'EC', @Codigo, @CCodigo, @DNI, @Afiliado, @Concepto, @Grupo,
                     @MontoS, @MontoD, @Moneda, @Reg, @Obs, @Serie, @Usuario, 1, GETDATE(), GETDATE());
                SELECT CAST(SCOPE_IDENTITY() AS int);
                """;

            await using var insertCmd = new SqlCommand(insertSql, connection, transaction);
            insertCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            insertCmd.Parameters.AddWithValue("@Recibo", reciboFinal);
            AddEgresoCajaParams(insertCmd, fecha, codigo, ccodigo, dni, afiliado, concepto, grupoNormalizado, monto, moneda, reg, obs, usuario, seriePrefix);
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

    public async Task AnularEgresoCajaAsync(
        int empresaId,
        string recibo,
        string usuario,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE dbo.Movimiento
            SET Afiliado = 'ANULADO',
                Concepto = 'ANULADO',
                MontoS = 0,
                MontoD = 0,
                Usuario = @Usuario,
                Estado = 0,
                FechaAnu = GETDATE(),
                FechaMod = GETDATE()
            WHERE EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(Recibo))) = UPPER(@Recibo)
              AND UPPER(LTRIM(RTRIM(Op))) = 'EC';
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Recibo", recibo.Trim());
        command.Parameters.AddWithValue("@Usuario", usuario);
        await command.ExecuteNonQueryAsync(cancellationToken);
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
        const string sql = """
            SELECT ISNULL(MAX(
                TRY_CAST(SUBSTRING(Recibo, LEN(@Prefix) + 2, 20) AS int)
            ), 0) + 1
            FROM dbo.Movimiento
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
        command.Parameters.AddWithValue("@MontoS", monto);
        command.Parameters.AddWithValue("@MontoD", 0m);
        command.Parameters.AddWithValue("@Moneda", moneda);
        command.Parameters.AddWithValue("@Reg", reg.HasValue ? reg.Value : DBNull.Value);
        command.Parameters.AddWithValue("@Obs", string.IsNullOrWhiteSpace(obs) ? DBNull.Value : obs.Trim());
        command.Parameters.AddWithValue("@Usuario", usuario);
        command.Parameters.AddWithValue("@Serie", serie);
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
    };

    public async Task<IReadOnlyList<GaleriaApi.Domain.Entities.DeudaPendiente>> ObtenerDeudasPendientesAsync(
        int empresaId,
        string tienda,
        int? reg,
        string grupo,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT MovimientoId, Fecha, FInicio, FFinal, MontoS, MontoD, UPPER(ISNULL(Moneda,'SOLES')), Mes, Anno
            FROM dbo.Movimiento
            WHERE EmpresaId = @EmpresaId
              AND Codigo    = @Tienda
              AND (@Reg IS NULL OR Reg = @Reg)
              AND Grupo     = @Grupo
              AND Recibo IS NULL
              AND ISNULL(Estado, 0) = 0
              AND Op = 'I'
            ORDER BY FInicio, MovimientoId;
            """;

        var items = new List<GaleriaApi.Domain.Entities.DeudaPendiente>();
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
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
                Anno:         r.IsDBNull(8) ? null : (int.TryParse(r.GetValue(8)?.ToString(), out var anno) ? anno : (int?)null)
            ));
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
                        Reg,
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
        // 'ALQUILER' in CtaCte.Grupo; filter fecha según grupo
        const string sql = """
            -- Cargos de CTA_CTE (Op='E')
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

            UNION ALL

            -- Cobros de Movimiento (Op='I')
            SELECT
                'S'                                          AS Op,
                m.Codigo                                     AS Tienda,
                m.Recibo,
                m.Fecha,
                'PAGO RECIBIDO'                              AS Concepto,
                TRY_CAST(m.Mes AS INT)                       AS Mes,
                m.Anno                                       AS Anno,
                ISNULL(m.MontoS, ISNULL(m.MontoD, 0))      AS Monto,
                m.Moneda,
                m.Piso,
                m.FInicio,
                m.FFinal
            FROM dbo.Movimiento m
            WHERE m.EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(m.Codigo)) = @Tienda
              AND (@Reg <= 0 OR m.Reg = @Reg)
              AND UPPER(LTRIM(RTRIM(m.Grupo))) = @Grupo              AND m.Op = 'I'
            ORDER BY Fecha ASC, Op DESC;
            """;

        var items = new List<EstadoCuentaLinea>();

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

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
        // Equivalente FoxPro "Ver Alquileres" (grupo=ALQUILER) y "Ver Deudas del Cliente" (grupo=MANTENIMIENTO):
        //   - Cargos  de CTA_CTE  WHERE GRUPO=@Grupo AND DNI=xdni [AND PUESTO=xpuesto]
        //   - Cobros  de Movimiento WHERE GRUPO=@Grupo AND DNI=xdni [AND CODIGO=xpuesto] AND CONCEPTO<>'ANULADO'
        //   - JOIN Padron en Puesto+Reg para filtrar cancela_al='CANCELADO' y activo='N'
        //   - ALQUILER: Fecha=FechaVen1, Concepto incluye rango de fechas
        //   - MANTENIMIENTO: Fecha=Hasta, Concepto sin rango de fechas (comentado en FoxPro)
        const string sql = """
            -- Cargos de CTA_CTE (Op='E')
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
            JOIN dbo.PadronActivo p ON p.EmpresaId = cc.EmpresaId
                              AND LTRIM(RTRIM(p.Puesto)) = LTRIM(RTRIM(cc.Puesto))
                              AND p.Reg = cc.Reg
            WHERE cc.EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(cc.Grupo))) = @Grupo
              AND cc.DNI = @Dni
              AND (@SoloTienda = 0 OR LTRIM(RTRIM(cc.Puesto)) = @Tienda)
              AND (p.CancelaAlquiler IS NULL OR UPPER(LTRIM(RTRIM(p.CancelaAlquiler))) <> 'CANCELADO')
              AND (p.Activo IS NULL OR UPPER(LTRIM(RTRIM(p.Activo))) <> 'N')

            UNION ALL

            -- Cobros de Movimiento (Op='S')
            SELECT
                'S'                                                                    AS Op,
                m.Codigo                                                               AS Tienda,
                m.Recibo,
                m.Fecha,
                LTRIM(RTRIM(m.Concepto))                                               AS Concepto,
                NULL                                                                   AS Mes,
                NULL                                                                   AS Anno,
                ISNULL(m.MontoS, ISNULL(m.MontoD, 0))                                  AS Monto,
                m.Moneda,
                m.Piso,
                m.FInicio,
                m.FFinal
            FROM dbo.Movimiento m
            JOIN dbo.PadronActivo p ON p.EmpresaId = m.EmpresaId
                              AND LTRIM(RTRIM(p.Puesto)) = LTRIM(RTRIM(m.Codigo))
                              AND p.Reg = m.Reg
            WHERE m.EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(m.Grupo))) = @Grupo
              AND m.DNI = @Dni
              AND m.Op = 'I'
              AND (@SoloTienda = 0 OR LTRIM(RTRIM(m.Codigo)) = @Tienda)
              AND (@IncluirAnulados = 1 OR UPPER(LTRIM(RTRIM(m.Concepto))) <> 'ANULADO')
              AND (p.CancelaAlquiler IS NULL OR UPPER(LTRIM(RTRIM(p.CancelaAlquiler))) <> 'CANCELADO')
              AND (p.Activo IS NULL OR UPPER(LTRIM(RTRIM(p.Activo))) <> 'N')

            ORDER BY Tienda ASC, Fecha ASC, Op DESC;
            """;

        var items = new List<EstadoCuentaLinea>();

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Dni", dni.Trim());
        command.Parameters.AddWithValue("@Tienda", string.IsNullOrWhiteSpace(tienda) ? (object)DBNull.Value : tienda.Trim());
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
            ORDER BY PadronId DESC;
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

        // 2. Cobros de Movimiento (FoxPro: SELECT * FROM movim WHERE CODIGO=tienda AND REG=reg AND GRUPO="ALQUILER")
        const string cobrosSql = """
            SELECT
                'S'                                             AS Op,
                m.Codigo                                        AS Tienda,
                m.Recibo,
                m.Fecha,
                LTRIM(RTRIM(ISNULL(m.Concepto, '')))            AS Concepto,
                NULL                                            AS Mes,
                NULL                                            AS Anno,
                ISNULL(m.MontoS, ISNULL(m.MontoD, 0))          AS Monto,
                m.Moneda,
                m.Piso,
                m.FInicio,
                m.FFinal
            FROM dbo.Movimiento m
            WHERE m.EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(m.Codigo)) = @Tienda
              AND m.Reg = @Reg
              AND UPPER(LTRIM(RTRIM(m.Grupo))) = 'ALQUILER'
              AND m.Op = 'I'
              AND (@IncluirAnulados = 1 OR UPPER(LTRIM(RTRIM(m.Concepto))) <> 'ANULADO')
            ORDER BY m.Fecha ASC;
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
        CancellationToken cancellationToken = default)
    {
        var op = string.IsNullOrWhiteSpace(tipoOp) ? "I" : tipoOp.Trim().ToUpperInvariant();

        const string sql = """
            SELECT
                m.MovimientoId,
                m.Recibo,
                m.Fecha,
                LTRIM(RTRIM(ISNULL(m.Codigo, '')))    AS Tienda,
                LTRIM(RTRIM(ISNULL(m.Afiliado, '')))  AS Inquilino,
                LTRIM(RTRIM(ISNULL(m.DNI, '')))        AS Dni,
                LTRIM(RTRIM(ISNULL(m.Concepto, '')))  AS Concepto,
                LTRIM(RTRIM(ISNULL(m.Grupo, '')))     AS Grupo,
                ISNULL(m.MontoS, ISNULL(m.MontoD, 0)) AS Monto,
                m.Moneda,
                LTRIM(RTRIM(ISNULL(m.Piso, '')))      AS Piso,
                m.Usuario,
                m.Estado,
                m.Reg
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
              AND NOT (m.Serie IS NULL AND m.Mes IS NOT NULL)
            ORDER BY m.Fecha DESC;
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
            });
        }
        return items;
    }

    /// <summary>
    /// Equivalente al botón DEUDORES del FoxPro Cuenta Corriente.
    /// Cargos: dbo.CtaCte WHERE FFinal &lt; hoy [AND grupo = @Grupo si no vacío].
    /// Pagos:  dbo.Movimiento sin filtro de grupo (igual que FoxPro).
    /// Solo incluye tiendas activas (Padron.Activo &lt;&gt; 'N').
    /// </summary>
    public async Task<IReadOnlyList<DeudorItem>> ObtenerDeudoresAsync(
        int empresaId,
        string grupo,
        CancellationToken cancellationToken = default)
    {
        bool filtrarGrupo = !string.IsNullOrWhiteSpace(grupo);
        string grupoUp    = filtrarGrupo ? grupo.Trim().ToUpperInvariant() : string.Empty;

        // FFinal puede ser NULL en registros de mantenimiento generados desde el web;
        // en ese caso se usa FechaVen como fecha de corte.
        string sql = """
            WITH Debts AS (
                SELECT
                    LTRIM(RTRIM(cc.Puesto))                                            AS Puesto,
                    cc.Reg,
                    LTRIM(RTRIM(cc.Piso))                                              AS Piso,
                    MAX(LTRIM(RTRIM(cc.Nombre)))                                       AS Nombre,
                    SUM(CASE WHEN UPPER(LTRIM(RTRIM(cc.Moneda))) IN ('SOLES','MN')
                             THEN ISNULL(cc.MontoD, 0) ELSE 0 END)                    AS DeudaSoles,
                    SUM(CASE WHEN UPPER(LTRIM(RTRIM(cc.Moneda))) IN ('DOLARES','ME','DOLAR')
                             THEN ISNULL(cc.MontoD, 0) ELSE 0 END)                    AS DeudaDolares
                FROM dbo.CtaCte cc
                WHERE cc.EmpresaId = @EmpresaId
                  AND ISNULL(cc.FFinal, cc.FechaVen) < CAST(GETDATE() AS date)
            """ + (filtrarGrupo ? "  AND UPPER(LTRIM(RTRIM(cc.Grupo))) = @Grupo\n" : "") + """
                GROUP BY LTRIM(RTRIM(cc.Puesto)), cc.Reg, LTRIM(RTRIM(cc.Piso))
            ),
            Payments AS (
                SELECT
                    LTRIM(RTRIM(m.Codigo))                                             AS Puesto,
                    m.Reg,
                    SUM(CASE WHEN UPPER(LTRIM(RTRIM(m.Moneda))) IN ('SOLES','MN')
                             THEN ISNULL(m.MontoS, 0) ELSE 0 END)                     AS PagoSoles,
                    SUM(CASE WHEN UPPER(LTRIM(RTRIM(m.Moneda))) IN ('DOLARES','ME','DOLAR')
                             THEN ISNULL(m.MontoD, 0) ELSE 0 END)                     AS PagoDolares
                FROM dbo.Movimiento m
                WHERE m.EmpresaId = @EmpresaId
                  AND m.Op = 'I'
            """ + (filtrarGrupo ? "  AND UPPER(LTRIM(RTRIM(m.Grupo))) = @Grupo\n" : "") + """
                GROUP BY LTRIM(RTRIM(m.Codigo)), m.Reg
            )
            SELECT
                d.Puesto,
                d.Piso,
                d.Nombre,
                d.DeudaSoles   - ISNULL(p.PagoSoles,   0) AS Soles,
                d.DeudaDolares - ISNULL(p.PagoDolares,  0) AS Dolares
            FROM Debts d
            JOIN dbo.PadronActivo pad
              ON pad.EmpresaId = @EmpresaId
             AND LTRIM(RTRIM(pad.Puesto)) = d.Puesto
             AND pad.Reg = d.Reg
            LEFT JOIN Payments p
              ON p.Puesto = d.Puesto AND p.Reg = d.Reg
            WHERE (d.DeudaSoles   - ISNULL(p.PagoSoles,   0)) > 0
               OR (d.DeudaDolares - ISNULL(p.PagoDolares,  0)) > 0
            ORDER BY d.Puesto;
            """;

        var items = new List<DeudorItem>();
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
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

    public async Task<Movimiento> AnularReciboAsync(
        int empresaId,
        string recibo,
        string usuario,
        CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var transaction = connection.BeginTransaction();

        try
        {
            // 1. Obtener el movimiento
            const string selectSql = """
                SELECT TOP 1 MovimientoId, Recibo, Fecha, Op, DNI, Afiliado, Concepto, Codigo,
                       Obs, MontoS, MontoD, TC, Soles, Moneda, Grupo, Reg, Piso,
                       FInicio, FFinal, Usuario, Estado, FechaCreacion
                FROM dbo.Movimiento
                WHERE EmpresaId = @EmpresaId AND LTRIM(RTRIM(Recibo)) = @Recibo;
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

            // 2. Marcar como anulado
            const string updateSql = """
                UPDATE dbo.Movimiento
                SET Estado   = 0,
                    FechaAnu = CAST(GETDATE() AS DATE)
                WHERE EmpresaId = @EmpresaId AND LTRIM(RTRIM(Recibo)) = @Recibo AND Estado = 1;
                """;

            await using var updateCmd = new SqlCommand(updateSql, connection, transaction);
            updateCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            updateCmd.Parameters.AddWithValue("@Recibo", recibo.Trim());
            await updateCmd.ExecuteNonQueryAsync(cancellationToken);

            // 3. Revertir SituacionActual solo para cobros (Op='I')
            if (string.Equals(mov.Op, "I", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(mov.Codigo))
            {
                var grupoUp = mov.Grupo?.ToUpperInvariant().Trim() ?? string.Empty;

                if (grupoUp == "ALQUILER")
                {
                    var montoD = mov.MontoD ?? 0m;
                    const string revAlquiler = """
                        UPDATE dbo.SituacionActual
                        SET ACuenta      = ACuenta      - @MontoPago,
                            SaldoDolares = SaldoDolares + @MontoPago,
                            R1 = CASE WHEN TotalDolares > 0
                                      THEN ROUND((ACuenta - @MontoPago) * Meses / TotalDolares, 4)
                                      ELSE 0 END,
                            R2 = Meses - CASE WHEN TotalDolares > 0
                                              THEN ROUND((ACuenta - @MontoPago) * Meses / TotalDolares, 4)
                                              ELSE 0 END
                        WHERE EmpresaId = @EmpresaId AND Tienda = @Tienda;
                        """;

                    await using var revCmd = new SqlCommand(revAlquiler, connection, transaction);
                    revCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                    revCmd.Parameters.AddWithValue("@Tienda", mov.Codigo.Trim());
                    revCmd.Parameters.AddWithValue("@MontoPago", montoD);
                    await revCmd.ExecuteNonQueryAsync(cancellationToken);
                }
                else if (grupoUp == "MANTENIMIENTO")
                {
                    var montoSoles = mov.Soles ?? mov.MontoS ?? 0m;
                    const string revMant = """
                        UPDATE dbo.SituacionActual
                        SET SaldoSoles = SaldoSoles + @MontoPago
                        WHERE EmpresaId = @EmpresaId AND Tienda = @Tienda;
                        """;

                    await using var revCmd = new SqlCommand(revMant, connection, transaction);
                    revCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                    revCmd.Parameters.AddWithValue("@Tienda", mov.Codigo.Trim());
                    revCmd.Parameters.AddWithValue("@MontoPago", montoSoles);
                    await revCmd.ExecuteNonQueryAsync(cancellationToken);
                }
            }

            await transaction.CommitAsync(cancellationToken);
            return mov;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}
