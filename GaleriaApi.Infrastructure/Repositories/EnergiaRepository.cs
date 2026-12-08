using System.Data;
using System.Globalization;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>
/// Lecturas de los medidores de energía, guardadas en el padrón como en FoxPro (LecturaAnterior,
/// LecturaActual y la lectura manual), y el factor y el redondeo en dbo.Constantes. Consumo (kW) y
/// Luz (S/) del padrón se mantienen al día porque los lee el Cuadro de Vencimiento.
/// </summary>
public sealed class EnergiaRepository : BaseRepository, IEnergiaRepository
{
    private static volatile bool _esquemaListo;
    private static readonly SemaphoreSlim CandadoEsquema = new(1, 1);

    public EnergiaRepository(IConfiguration configuration) : base(configuration) { }

    // 024: lectura manual del medidor, pendiente hasta convertirla en L. Actual.
    private const string SqlAgregarLecturaManual = """
        IF COL_LENGTH('dbo.Padron', 'LecturaManual') IS NULL
            ALTER TABLE dbo.Padron ADD LecturaManual decimal(10,2) NULL;
        """;

    // Las tiendas de la pantalla y de las conversiones: el filtro de FoxPro (activo≠N, ACTUAL).
    private const string FiltroActivas = """
        p.EmpresaId = @EmpresaId
                  AND p.BorradoLogico = 0
                  AND ISNULL(p.Activo, '') <> 'N'
                  AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) = 'ACTUAL'
        """;

    /// <summary>Energia.CalcularConsumo en SQL, sobre las expresiones de las dos lecturas.</summary>
    private static string ImporteSql(string actual, string anterior) => $"""
        CASE WHEN {actual} - {anterior} > 0 AND @Factor > 0
                     THEN CASE WHEN @Redondear = 1 THEN CEILING(({actual} - {anterior}) * @Factor)
                               ELSE ROUND(({actual} - {anterior}) * @Factor, 2) END
                     ELSE 0 END
        """;

    private static async Task AsegurarEsquemaAsync(SqlConnection conn, CancellationToken ct)
    {
        if (_esquemaListo) return;

        await CandadoEsquema.WaitAsync(ct);
        try
        {
            if (_esquemaListo) return;
            try
            {
                await using var cmd = new SqlCommand(SqlAgregarLecturaManual, conn);
                await cmd.ExecuteNonQueryAsync(ct);
            }
            // 2705: la columna ya existe; pasa si dos instancias de la API la agregan a la vez.
            catch (SqlException ex) when (ex.Number == 2705)
            {
            }
            _esquemaListo = true;
        }
        finally
        {
            CandadoEsquema.Release();
        }
    }

    // ── configuración ───────────────────────────────────────────────────────

    public async Task<EnergiaConfiguracion> ObtenerConfiguracionAsync(int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT Clave, Valor, FechaModificacion
            FROM dbo.Constantes
            WHERE EmpresaId = @EmpresaId AND Clave IN (@ClaveFactor, @ClaveRedondear);
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@ClaveFactor", Energia.ClaveFactor);
        cmd.Parameters.AddWithValue("@ClaveRedondear", Energia.ClaveRedondear);

        var factor = Energia.FactorPorDefecto;
        var redondear = true;
        DateTime? fecha = null;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var clave = reader.GetString(0);
            var valor = reader.GetString(1).Trim();
            var modificada = reader.GetDateTime(2);
            if (string.Equals(clave, Energia.ClaveFactor, StringComparison.OrdinalIgnoreCase))
            {
                if (decimal.TryParse(valor.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var f)
                    && f > 0)
                    factor = f;
            }
            else
            {
                redondear = valor.ToUpperInvariant() is not ("N" or "NO" or "0" or "FALSE");
            }
            fecha = fecha is null || modificada > fecha ? modificada : fecha;
        }

        return new EnergiaConfiguracion { Factor = factor, Redondear = redondear, FechaModificacion = fecha };
    }

    public async Task GuardarConfiguracionAsync(
        int empresaId, decimal factor, bool redondear, CancellationToken ct = default)
    {
        var sql = $"""
            MERGE dbo.Constantes WITH (HOLDLOCK) AS t
            USING (VALUES
                (@ClaveFactor,    @ValorFactor,    N'Energía eléctrica: soles por kW'),
                (@ClaveRedondear, @ValorRedondear, N'Energía eléctrica: consumo redondeado hacia arriba a soles enteros (S/N)')
            ) AS s (Clave, Valor, Descripcion)
            ON t.EmpresaId = @EmpresaId AND t.Clave = s.Clave
            WHEN MATCHED AND t.Valor <> s.Valor THEN
                UPDATE SET Valor = s.Valor, FechaModificacion = GETDATE()
            WHEN NOT MATCHED THEN
                INSERT (EmpresaId, Clave, Valor, Descripcion, Grupo, FechaModificacion)
                VALUES (@EmpresaId, s.Clave, s.Valor, s.Descripcion, N'TARIFAS', GETDATE());

            -- Con el factor nuevo cambia el consumo en soles de las lecturas que ya están en el padrón.
            UPDATE p SET
                Consumo = ISNULL(p.LecturaActual, 0) - ISNULL(p.LecturaAnterior, 0),
                Luz     = {ImporteSql("ISNULL(p.LecturaActual, 0)", "ISNULL(p.LecturaAnterior, 0)")}
            FROM dbo.Padron p
            WHERE {FiltroActivas}
              AND ISNULL(p.LecturaActual, 0) > ISNULL(p.LecturaAnterior, 0);
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            await using var cmd = new SqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@ClaveFactor", Energia.ClaveFactor);
            cmd.Parameters.AddWithValue("@ClaveRedondear", Energia.ClaveRedondear);
            cmd.Parameters.AddWithValue("@ValorFactor", factor.ToString("0.####", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@ValorRedondear", redondear ? "S" : "N");
            AgregarCalculo(cmd, factor, redondear);
            await cmd.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    // ── lecturas ────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<EnergiaFila>> ObtenerFilasAsync(
        int empresaId, int mes, int anno, int? padronId = null, CancellationToken ct = default)
    {
        // El socio es el inquilino que ocupa la tienda; Padron.Nombre suele traer la etiqueta del
        // local. La deuda del período es la de E004 o LUZ, con el cobro aplicado a su cuota.
        var sql = $"""
            SELECT
                p.PadronId,
                LTRIM(RTRIM(p.Puesto)),
                COALESCE(NULLIF(LTRIM(RTRIM(p.PisoTexto)), ''), pi.Nombre, ''),
                ISNULL(NULLIF(LTRIM(RTRIM(i.Nombre)), ''), ISNULL(LTRIM(RTRIM(p.Nombre)), '')),
                ISNULL(p.Reg, 0),
                ISNULL(LTRIM(RTRIM(p.Situacion)), ''),
                CASE WHEN {SqlTiendaLibre.EsLibreP} THEN 1 ELSE 0 END,
                ISNULL(p.LecturaAnterior, 0),
                ISNULL(p.LecturaActual, 0),
                p.LecturaManual,
                cc.Recibo,
                cc.MontoD,
                ISNULL(mv.Pagado, 0),
                ISNULL(mv.Estado, 0),
                -- Contrato que terminó antes del mes y sigue ACTUAL (nadie lo renovó ni lo cerró): se avisa.
                CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) = 'ACTUAL' AND p.FechaFin IS NOT NULL
                          AND p.FechaFin < DATEFROMPARTS(@Anno, TRY_CAST(@Mes AS int), 1) THEN 1 ELSE 0 END
            FROM dbo.Padron p
            LEFT JOIN dbo.Piso pi     ON pi.PisoId = p.PisoId
            LEFT JOIN dbo.Inquilino i ON i.InquilinoId = p.InquilinoId
            OUTER APPLY (
                SELECT TOP 1 c.Recibo, c.MontoD, c.Concepto
                FROM dbo.CtaCte c
                WHERE c.EmpresaId = p.EmpresaId
                  AND LTRIM(RTRIM(c.Puesto)) = LTRIM(RTRIM(p.Puesto))
                  AND LTRIM(RTRIM(c.Mes))    = @Mes
                  AND c.Anno                 = @Anno
                  AND LTRIM(RTRIM(c.CConcepto)) IN (@CConcepto, @CConceptoAnterior)
                  AND UPPER(LTRIM(RTRIM(ISNULL(c.Concepto, '')))) <> 'ANULADO'
                ORDER BY c.CtaCteId DESC
            ) cc
            OUTER APPLY (
                SELECT TOP 1
                    CAST(ISNULL(m.Estado, 0) AS int) AS Estado,
                    ISNULL((SELECT SUM(pc.Monto) FROM dbo.PagoCuota pc
                            WHERE pc.EmpresaId = m.EmpresaId
                              AND pc.CuotaId   = m.MovimientoId
                              AND pc.Anulado   = 0), 0) AS Pagado
                FROM dbo.Movimiento m
                WHERE cc.Recibo IS NOT NULL
                  AND m.EmpresaId = p.EmpresaId
                  AND LTRIM(RTRIM(ISNULL(m.Codigo, ''))) = LTRIM(RTRIM(p.Puesto))
                  AND m.Grupo = 'MANTENIMIENTO'
                  AND m.Op    = 'I'
                  AND m.Serie IS NULL
                  AND UPPER(LTRIM(RTRIM(ISNULL(m.Concepto, '')))) = UPPER(LTRIM(RTRIM(cc.Concepto)))
                  AND LTRIM(RTRIM(ISNULL(m.Mes, ''))) = @Mes
                  AND m.Anno = @Anno
                ORDER BY m.MovimientoId DESC
            ) mv
            WHERE {FiltroActivas}
              AND (@PadronId IS NULL OR p.PadronId = @PadronId)
            ORDER BY LTRIM(RTRIM(p.Puesto)), p.PadronId;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await AsegurarEsquemaAsync(conn, ct);

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Mes", mes.ToString(CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("@Anno", anno);
        cmd.Parameters.AddWithValue("@CConcepto", Energia.CConcepto);
        cmd.Parameters.AddWithValue("@CConceptoAnterior", Energia.CConceptoAnterior);
        cmd.Parameters.Add(new SqlParameter("@PadronId", SqlDbType.Int) { Value = (object?)padronId ?? DBNull.Value });

        var filas = new List<EnergiaFila>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            filas.Add(new EnergiaFila
            {
                PadronId        = reader.GetInt32(0),
                Puesto          = reader.GetString(1),
                Piso            = reader.GetString(2),
                Socio           = reader.GetString(3),
                Reg             = reader.GetInt32(4),
                Situacion       = reader.GetString(5),
                Libre           = reader.GetInt32(6) == 1,
                LecturaAnterior = reader.GetDecimal(7),
                LecturaActual   = reader.GetDecimal(8),
                LecturaManual   = reader.IsDBNull(9) ? null : reader.GetDecimal(9),
                ReciboMes       = reader.IsDBNull(10) ? null : reader.GetString(10),
                MontoMes        = reader.IsDBNull(11) ? null : reader.GetDecimal(11),
                PagadoMes       = reader.GetDecimal(12),
                CobradaMes      = reader.GetInt32(13) == 1,
                VencidoSinRenovar = reader.GetInt32(14) == 1,
            });
        }
        return filas;
    }

    public async Task<bool> GuardarLecturaAsync(
        int empresaId, int padronId, string campo, decimal? valor, decimal factor, bool redondear,
        CancellationToken ct = default)
    {
        var sql = $"""
            UPDATE p SET
                LecturaAnterior   = CASE WHEN @Campo = 'anterior' THEN @Valor ELSE p.LecturaAnterior END,
                LecturaActual     = CASE WHEN @Campo = 'actual'   THEN @Valor ELSE p.LecturaActual END,
                LecturaManual     = CASE WHEN @Campo = 'manual'   THEN @Valor ELSE p.LecturaManual END,
                FechaModificacion = GETDATE()
            FROM dbo.Padron p
            WHERE {FiltroActivas}
              AND p.PadronId = @PadronId;

            IF @@ROWCOUNT = 0
            BEGIN
                SELECT 0;
                RETURN;
            END

            UPDATE p SET
                Consumo = CASE WHEN ISNULL(p.LecturaActual, 0) > ISNULL(p.LecturaAnterior, 0)
                               THEN ISNULL(p.LecturaActual, 0) - ISNULL(p.LecturaAnterior, 0) ELSE 0 END,
                Luz     = {ImporteSql("ISNULL(p.LecturaActual, 0)", "ISNULL(p.LecturaAnterior, 0)")}
            FROM dbo.Padron p
            WHERE p.EmpresaId = @EmpresaId
              AND p.PadronId = @PadronId;

            SELECT 1;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await AsegurarEsquemaAsync(conn, ct);

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@PadronId", padronId);
        cmd.Parameters.AddWithValue("@Campo", campo);
        AgregarDecimal(cmd, "@Valor", valor, 2);
        AgregarCalculo(cmd, factor, redondear);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1;
    }

    public async Task<int> GuardarLecturasManualesAsync(
        int empresaId, IReadOnlyList<(int PadronId, decimal? Valor)> lineas, CancellationToken ct = default)
    {
        var sql = $"""
            UPDATE p SET LecturaManual = @Valor, FechaModificacion = GETDATE()
            FROM dbo.Padron p
            WHERE {FiltroActivas}
              AND p.PadronId = @PadronId;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await AsegurarEsquemaAsync(conn, ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            var encontradas = 0;
            foreach (var (padronId, valor) in lineas)
            {
                await using var cmd = new SqlCommand(sql, conn, tx);
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                cmd.Parameters.AddWithValue("@PadronId", padronId);
                AgregarDecimal(cmd, "@Valor", valor, 2);
                encontradas += await cmd.ExecuteNonQueryAsync(ct);
            }
            await tx.CommitAsync(ct);
            return encontradas;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    // ── conversiones ────────────────────────────────────────────────────────

    public async Task<EnergiaConversionResultado> ConvertirActualEnAnteriorAsync(
        int empresaId, CancellationToken ct = default)
    {
        // Solo las que tienen L. Actual: en las que ya está en cero, repetirlo borraría la L. Anterior.
        // Las que ya estaban en cero se cuentan antes: después de convertir, todas lo están.
        var sql = $"""
            DECLARE @YaConvertidas int =
                (SELECT COUNT(*) FROM dbo.Padron p WHERE {FiltroActivas} AND ISNULL(p.LecturaActual, 0) = 0);

            UPDATE p SET
                LecturaAnterior   = p.LecturaActual,
                LecturaActual     = 0,
                Consumo           = 0,
                Luz               = 0,
                FechaModificacion = GETDATE()
            FROM dbo.Padron p
            WHERE {FiltroActivas}
              AND ISNULL(p.LecturaActual, 0) > 0;

            DECLARE @Convertidas int = @@ROWCOUNT;

            SELECT @Convertidas, @YaConvertidas, 0, 0;
            """;

        return await ConvertirAsync(empresaId, sql, cmd => { }, ct);
    }

    public async Task<EnergiaConversionResultado> ConvertirManualEnActualAsync(
        int empresaId, int mes, int anno, decimal factor, bool redondear, CancellationToken ct = default)
    {
        // Solo con lectura manual y la L. Actual ya convertida (en cero): si no, la lectura nueva
        // pisaría la del mes. Lo convertido queda anotado en el historial del período.
        var sql = $"""
            DECLARE @Convertidas TABLE (PadronId int PRIMARY KEY);

            UPDATE p SET
                LecturaActual     = p.LecturaManual,
                LecturaManual     = NULL,
                Consumo           = CASE WHEN p.LecturaManual > ISNULL(p.LecturaAnterior, 0)
                                         THEN p.LecturaManual - ISNULL(p.LecturaAnterior, 0) ELSE 0 END,
                Luz               = {ImporteSql("p.LecturaManual", "ISNULL(p.LecturaAnterior, 0)")},
                FechaModificacion = GETDATE()
            OUTPUT inserted.PadronId INTO @Convertidas (PadronId)
            FROM dbo.Padron p
            WHERE {FiltroActivas}
              AND ISNULL(p.LecturaManual, 0) > 0
              AND ISNULL(p.LecturaActual, 0) = 0;

            MERGE dbo.PadronLectura AS t
            USING (
                SELECT p.PadronId, p.LecturaAnterior, p.LecturaActual, p.Consumo, p.Luz
                FROM dbo.Padron p
                JOIN @Convertidas c ON c.PadronId = p.PadronId
            ) AS s ON t.PadronId = s.PadronId AND t.Anno = @Anno AND t.Mes = @MesTexto
            WHEN MATCHED THEN
                UPDATE SET t.LecturaAnterior = s.LecturaAnterior, t.LecturaActual = s.LecturaActual,
                           t.Consumo = s.Consumo, t.Luz = s.Luz, t.FechaModificacion = GETDATE()
            WHEN NOT MATCHED BY TARGET THEN
                INSERT (PadronId, Anno, Mes, LecturaAnterior, LecturaActual, Consumo, Luz, FechaCreacion, FechaModificacion)
                VALUES (s.PadronId, @Anno, @MesTexto, s.LecturaAnterior, s.LecturaActual, s.Consumo, s.Luz, GETDATE(), GETDATE());

            SELECT
                (SELECT COUNT(*) FROM @Convertidas),
                0,
                (SELECT COUNT(*) FROM dbo.Padron p
                 WHERE {FiltroActivas} AND ISNULL(p.LecturaManual, 0) > 0 AND ISNULL(p.LecturaActual, 0) > 0),
                (SELECT COUNT(*) FROM dbo.Padron p
                 WHERE {FiltroActivas} AND ISNULL(p.LecturaManual, 0) <= 0
                   AND NOT EXISTS (SELECT 1 FROM @Convertidas c WHERE c.PadronId = p.PadronId));
            """;

        return await ConvertirAsync(empresaId, sql, cmd =>
        {
            cmd.Parameters.AddWithValue("@Anno", anno);
            cmd.Parameters.AddWithValue("@MesTexto", mes.ToString(CultureInfo.InvariantCulture));
            AgregarCalculo(cmd, factor, redondear);
        }, ct);
    }

    /// <summary>Corre una conversión con el candado de lecturas de la empresa: dos a la vez se pisarían.</summary>
    private async Task<EnergiaConversionResultado> ConvertirAsync(
        int empresaId, string sql, Action<SqlCommand> parametros, CancellationToken ct)
    {
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await AsegurarEsquemaAsync(conn, ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            await TomarCandadoAsync(conn, tx, $"energia:lecturas:{empresaId}", ct);

            await using var cmd = new SqlCommand(sql, conn, tx) { CommandTimeout = 120 };
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            parametros(cmd);

            EnergiaConversionResultado resultado;
            await using (var reader = await cmd.ExecuteReaderAsync(ct))
            {
                if (!await reader.ReadAsync(ct))
                    throw new InvalidOperationException("La conversión no devolvió resultado.");
                resultado = new EnergiaConversionResultado
                {
                    Convertidas          = reader.GetInt32(0),
                    YaConvertidas        = reader.GetInt32(1),
                    FaltaConvertirActual = reader.GetInt32(2),
                    SinLecturaManual     = reader.GetInt32(3),
                };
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
                "Otra persona está convirtiendo las lecturas de energía. Inténtelo de nuevo en unos segundos.");
    }

    private static void AgregarCalculo(SqlCommand cmd, decimal factor, bool redondear)
    {
        AgregarDecimal(cmd, "@Factor", factor, 4);
        cmd.Parameters.Add(new SqlParameter("@Redondear", SqlDbType.Bit) { Value = redondear });
    }

    private static void AgregarDecimal(SqlCommand cmd, string nombre, decimal? valor, byte escala)
    {
        cmd.Parameters.Add(new SqlParameter(nombre, SqlDbType.Decimal)
        {
            Precision = 18,
            Scale = escala,
            Value = (object?)valor ?? DBNull.Value,
        });
    }
}
