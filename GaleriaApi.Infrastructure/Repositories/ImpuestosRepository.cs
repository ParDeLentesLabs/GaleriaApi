using System.Data;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class ImpuestosRepository : BaseRepository, IImpuestosRepository
{
    public ImpuestosRepository(IConfiguration configuration) : base(configuration) { }

    private const string ColumnasPeriodo = """
        PeriodoId, EmpresaId, Anio, Mes, Descripcion, Estado, FechaCreacion, FechaCierre,
        FechaVencimiento, TipoCambio, FechaEmision
        """;

    private const string ColumnasArrendamiento = """
        ArrendamientoId, EmpresaId, PeriodoId, Reg, Tienda, Nombre, Piso, Documento, Metraje, Upe,
        Moneda, Monto, TipoCambio, Porcentaje, MontoBruto, IGV, MontoNeto, ImpuestoRenta,
        NumeroOrden, FechaPago, Interes, ImportePagado, Estado, FechaCalculo, Orden
        """;

    // ── Constantes impuesto ───────────────────────────────────────────────
    public async Task<ConstanteImpuesto?> ObtenerConstantesAsync(int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT ConstanteImpuestoId, EmpresaId, PorcentajeRenta, PorcentajeIGV,
                   UIT, TasaRetencion, Observacion, FechaModificacion
            FROM dbo.ConstantesImpuesto
            WHERE EmpresaId = @EmpresaId;
            """;

        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? MapConstante(r) : null;
    }

    public async Task<int> GuardarConstantesAsync(ConstanteImpuesto entity, CancellationToken ct = default)
    {
        const string sql = """
            IF EXISTS (SELECT 1 FROM dbo.ConstantesImpuesto WHERE EmpresaId = @EmpresaId)
                UPDATE dbo.ConstantesImpuesto
                SET PorcentajeRenta = @PorcentajeRenta,
                    PorcentajeIGV   = @PorcentajeIGV,
                    UIT             = @UIT,
                    TasaRetencion   = @TasaRetencion,
                    Observacion     = @Observacion,
                    FechaModificacion = GETUTCDATE()
                WHERE EmpresaId = @EmpresaId;
            ELSE
                INSERT INTO dbo.ConstantesImpuesto
                    (EmpresaId, PorcentajeRenta, PorcentajeIGV, UIT, TasaRetencion, Observacion)
                VALUES (@EmpresaId, @PorcentajeRenta, @PorcentajeIGV, @UIT, @TasaRetencion, @Observacion);
            SELECT @@ROWCOUNT;
            """;

        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId",      entity.EmpresaId);
        cmd.Parameters.AddWithValue("@PorcentajeRenta", entity.PorcentajeRenta);
        cmd.Parameters.AddWithValue("@PorcentajeIGV",   entity.PorcentajeIGV);
        cmd.Parameters.AddWithValue("@UIT",             entity.UIT);
        cmd.Parameters.AddWithValue("@TasaRetencion",   entity.TasaRetencion);
        cmd.Parameters.AddWithValue("@Observacion",     entity.Observacion);
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    // ── Periodos ──────────────────────────────────────────────────────────
    public async Task<IReadOnlyList<PeriodoImpuesto>> ListarPeriodosAsync(int empresaId, CancellationToken ct = default)
    {
        var sql = $"""
            SELECT {ColumnasPeriodo},
                   (SELECT COUNT(*) FROM dbo.Arrendamiento a WHERE a.PeriodoId = p.PeriodoId) AS Filas,
                   (SELECT COUNT(*) FROM dbo.Arrendamiento a
                    WHERE a.PeriodoId = p.PeriodoId
                      AND (LEN(LTRIM(RTRIM(ISNULL(a.NumeroOrden, '')))) > 0 OR a.FechaPago IS NOT NULL)) AS Pagadas,
                   (SELECT ISNULL(SUM(a.ImpuestoRenta), 0) FROM dbo.Arrendamiento a WHERE a.PeriodoId = p.PeriodoId) AS TotalTributo
            FROM dbo.PeriodosImpuesto p
            WHERE EmpresaId = @EmpresaId
            ORDER BY Anio DESC, Mes DESC;
            """;

        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<PeriodoImpuesto>();
        while (await r.ReadAsync(ct))
        {
            var periodo = MapPeriodo(r);
            periodo.Filas        = r.GetInt32(r.GetOrdinal("Filas"));
            periodo.Pagadas      = r.GetInt32(r.GetOrdinal("Pagadas"));
            periodo.TotalTributo = r.GetDecimal(r.GetOrdinal("TotalTributo"));
            list.Add(periodo);
        }
        return list;
    }

    public async Task<PeriodoImpuesto?> ObtenerPeriodoAsync(int empresaId, int anio, int mes, CancellationToken ct = default)
    {
        var sql = $"""
            SELECT {ColumnasPeriodo}
            FROM dbo.PeriodosImpuesto
            WHERE EmpresaId = @EmpresaId AND Anio = @Anio AND Mes = @Mes;
            """;

        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Anio", anio);
        cmd.Parameters.AddWithValue("@Mes", mes);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? MapPeriodo(r) : null;
    }

    public async Task<PeriodoImpuesto?> ObtenerPeriodoPorIdAsync(int periodoId, int empresaId, CancellationToken ct = default)
    {
        var sql = $"""
            SELECT {ColumnasPeriodo}
            FROM dbo.PeriodosImpuesto
            WHERE PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId;
            """;

        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@PeriodoId", periodoId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? MapPeriodo(r) : null;
    }

    public async Task<int> InsertarPeriodoAsync(PeriodoImpuesto periodo, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO dbo.PeriodosImpuesto (EmpresaId, Anio, Mes, Descripcion, Estado, FechaVencimiento, TipoCambio)
            VALUES (@EmpresaId, @Anio, @Mes, @Descripcion, 'ABIERTO', @FechaVencimiento, @TipoCambio);
            SELECT CAST(SCOPE_IDENTITY() AS int);
            """;

        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId",   periodo.EmpresaId);
        cmd.Parameters.AddWithValue("@Anio",         periodo.Anio);
        cmd.Parameters.AddWithValue("@Mes",          periodo.Mes);
        cmd.Parameters.AddWithValue("@Descripcion",  periodo.Descripcion);
        cmd.Parameters.Add("@FechaVencimiento", SqlDbType.Date).Value = (object?)periodo.FechaVencimiento ?? DBNull.Value;
        cmd.Parameters.Add(Decimal("@TipoCambio", periodo.TipoCambio, 10, 3));
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    public async Task<int> ActualizarPeriodoAsync(PeriodoImpuesto periodo, CancellationToken ct = default)
    {
        const string sql = """
            UPDATE dbo.PeriodosImpuesto
            SET FechaVencimiento = @FechaVencimiento,
                TipoCambio       = @TipoCambio
            WHERE PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId;
            SELECT @@ROWCOUNT;
            """;

        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@PeriodoId", periodo.PeriodoId);
        cmd.Parameters.AddWithValue("@EmpresaId", periodo.EmpresaId);
        cmd.Parameters.Add("@FechaVencimiento", SqlDbType.Date).Value = (object?)periodo.FechaVencimiento ?? DBNull.Value;
        cmd.Parameters.Add(Decimal("@TipoCambio", periodo.TipoCambio, 10, 3));
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    public async Task<int> EliminarPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            DELETE FROM dbo.PeriodosImpuesto
            WHERE PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId
              AND NOT EXISTS (SELECT 1 FROM dbo.Arrendamiento a WHERE a.PeriodoId = @PeriodoId);
            SELECT @@ROWCOUNT;
            """;

        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@PeriodoId", periodoId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    public async Task<int> CerrarPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            UPDATE dbo.PeriodosImpuesto
            SET Estado = 'CERRADO', FechaCierre = GETUTCDATE()
            WHERE PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId AND Estado = 'ABIERTO';
            SELECT @@ROWCOUNT;
            """;

        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@PeriodoId", periodoId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    /// <summary>
    /// Vuelve a abrir un periodo cerrado para poder recalcularlo. Cerrar era irreversible
    /// desde la aplicacion y obligaba a tocar la base a mano.
    /// </summary>
    public async Task<int> ReabrirPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            UPDATE dbo.PeriodosImpuesto
            SET Estado = 'ABIERTO', FechaCierre = NULL
            WHERE PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId AND Estado = 'CERRADO';
            SELECT @@ROWCOUNT;
            """;

        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@PeriodoId", periodoId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    public async Task<decimal?> ObtenerTipoCambioSunatAsync(DateTime hasta, CancellationToken ct = default)
    {
        const string sql = """
            SELECT COALESCE(
                (SELECT TOP 1 Compra FROM dbo.TipoCambioSunat WHERE Fecha <= @Hasta AND Compra > 0 ORDER BY Fecha DESC),
                (SELECT TOP 1 Compra FROM dbo.TipoCambioSunat WHERE Compra > 0 ORDER BY Fecha DESC));
            """;

        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add("@Hasta", SqlDbType.Date).Value = hasta.Date;
        var valor = await cmd.ExecuteScalarAsync(ct);
        return valor is null or DBNull ? null : Convert.ToDecimal(valor);
    }

    // ── Arrendamiento ────────────────────────────────────────────────────
    public async Task<IReadOnlyList<ContratoImpuesto>> ListarContratosVigentesAsync(
        int empresaId, DateTime? desde = null, DateTime? hasta = null, CancellationToken ct = default)
    {
        // Como arren.scx (Form1.Init): el padrón con activo<>"N", en el orden de los pisos, con el
        // RUC del inquilino o su DNI si no tiene. Una fila por tienda y sin las tiendas libres. El
        // nombre y el documento salen de la ficha del inquilino, como en el Padrón y en Cobranza;
        // si no la tiene, del contrato.
        // Con el período (desde/hasta) manda el contrato que estuvo vigente ESE mes, aunque hoy
        // figure VENCIDO: si se renueva el 1 de diciembre, noviembre se sigue declarando con el
        // alquiler de noviembre y no con el del contrato nuevo. Si la tienda no tuvo contrato en
        // el mes, se usa el ACTUAL, que es lo que hacía FoxPro.
        const string sql = $"""
            ;WITH c AS (
                SELECT p.Reg,
                       LTRIM(RTRIM(p.Puesto)) AS Tienda,
                       ISNULL(CASE WHEN p.PisoId IS NOT NULL
                                   THEN COALESCE(NULLIF(piso.Nombre, ''), CAST(piso.Numero AS nvarchar(50)))
                                   ELSE NULLIF(p.PisoTexto, '') END, '') AS Piso,
                       LTRIM(RTRIM(COALESCE(NULLIF(LTRIM(RTRIM(i.Nombre)), ''), p.Nombre, ''))) AS Nombre,
                       COALESCE(NULLIF(LTRIM(RTRIM(i.Ruc)), ''), NULLIF(LTRIM(RTRIM(p.RUC)), ''),
                                NULLIF(LTRIM(RTRIM(i.Dni)), ''), LTRIM(RTRIM(ISNULL(p.DNI, '')))) AS Documento,
                       p.Metraje,
                       LTRIM(RTRIM(ISNULL(p.Upe, ''))) AS Upe,
                       ISNULL(p.Moneda, 'SOLES') AS Moneda,
                       ISNULL(p.PagoMensual, 0) AS PagoMensual,
                       p.FechaFin,
                       CASE WHEN p.PisoId IS NULL THEN 1 ELSE 0 END AS SinPiso,
                       piso.Numero AS PisoNumero,
                       ROW_NUMBER() OVER (PARTITION BY LTRIM(RTRIM(p.Puesto))
                                          ORDER BY CASE WHEN @Desde IS NOT NULL
                                                          AND p.FechaInicio <= @Hasta
                                                          AND (p.FechaFin IS NULL OR p.FechaFin >= @Desde)
                                                        THEN 0 ELSE 1 END,
                                                   p.FechaInicio DESC, p.PadronId DESC) AS rn
                FROM dbo.Padron p
                LEFT JOIN dbo.Piso piso ON piso.PisoId = p.PisoId
                LEFT JOIN dbo.Inquilino i ON i.InquilinoId = p.InquilinoId AND i.EmpresaId = p.EmpresaId
                WHERE p.EmpresaId = @EmpresaId
                  AND ISNULL(p.BorradoLogico, 0) = 0
                  AND ISNULL(p.Activo, 'S') <> 'N'
                  AND (UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) = 'ACTUAL'
                       OR (@Desde IS NOT NULL
                           AND p.FechaInicio <= @Hasta
                           AND (p.FechaFin IS NULL OR p.FechaFin >= @Desde)))
                  AND {SqlTiendaLibre.NoLibreP}
                  AND LEN(LTRIM(RTRIM(ISNULL(p.Puesto, '')))) > 0
            )
            SELECT Reg, Tienda, Piso, Nombre, Documento, Metraje, Upe, Moneda, PagoMensual, FechaFin
            FROM c
            WHERE rn = 1
            ORDER BY SinPiso, PisoNumero, Piso, Tienda, Reg;
            """;

        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.Add("@Desde", SqlDbType.Date).Value = (object?)desde?.Date ?? DBNull.Value;
        cmd.Parameters.Add("@Hasta", SqlDbType.Date).Value = (object?)hasta?.Date ?? DBNull.Value;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<ContratoImpuesto>();
        while (await r.ReadAsync(ct))
        {
            list.Add(new ContratoImpuesto
            {
                Reg         = r.IsDBNull(0) ? 0 : r.GetInt32(0),
                Tienda      = r.GetString(1),
                Piso        = r.GetString(2),
                Nombre      = r.GetString(3),
                Documento   = r.GetString(4),
                Metraje     = r.IsDBNull(5) ? null : r.GetDecimal(5),
                Upe         = r.GetString(6),
                Moneda      = r.GetString(7),
                PagoMensual = r.GetDecimal(8),
                FechaFin    = r.IsDBNull(9) ? null : r.GetDateTime(9),
            });
        }
        return list;
    }

    public async Task<IReadOnlyList<Arrendamiento>> ListarArrendamientoAsync(int periodoId, int empresaId, CancellationToken ct = default)
    {
        var sql = $"""
            SELECT {ColumnasArrendamiento}
            FROM dbo.Arrendamiento
            WHERE PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId
            ORDER BY ISNULL(Orden, 2147483647), Tienda;
            """;

        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@PeriodoId", periodoId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<Arrendamiento>();
        while (await r.ReadAsync(ct))
            list.Add(MapArrendamiento(r));
        return list;
    }

    public async Task ReemplazarArrendamientoAsync(
        int periodoId, int empresaId, IReadOnlyList<Arrendamiento> filas, decimal tipoCambio, DateTime fechaEmision,
        CancellationToken ct = default)
    {
        await using var conn = await AbrirAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            await ComprobarAbiertoAsync(conn, tx, periodoId, empresaId, ct);

            // FoxPro borraba y volvía a grabar el período entero, aunque ya se hubiera pagado.
            // Aquí no: lo pagado se corrige fila por fila en Datos de SUNAT.
            await using (var pagos = new SqlCommand("""
                SELECT COUNT(*) FROM dbo.Arrendamiento
                WHERE PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId
                  AND (LEN(LTRIM(RTRIM(ISNULL(NumeroOrden, '')))) > 0 OR FechaPago IS NOT NULL);
                """, conn, tx))
            {
                pagos.Parameters.AddWithValue("@PeriodoId", periodoId);
                pagos.Parameters.AddWithValue("@EmpresaId", empresaId);
                var conPago = Convert.ToInt32(await pagos.ExecuteScalarAsync(ct));
                if (conPago > 0)
                {
                    throw new InvalidOperationException(
                        $"El período ya tiene {conPago} pago(s) a SUNAT registrado(s): no se puede volver a grabar entero. " +
                        "Corrige esas filas en Datos de SUNAT.");
                }
            }

            await using (var borrar = new SqlCommand(
                "DELETE FROM dbo.Arrendamiento WHERE PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId;", conn, tx))
            {
                borrar.Parameters.AddWithValue("@PeriodoId", periodoId);
                borrar.Parameters.AddWithValue("@EmpresaId", empresaId);
                await borrar.ExecuteNonQueryAsync(ct);
            }

            await InsertarFilasAsync(conn, tx, periodoId, empresaId, filas, ct);

            await using (var periodo = new SqlCommand("""
                UPDATE dbo.PeriodosImpuesto
                SET TipoCambio = @TipoCambio, FechaEmision = @FechaEmision
                WHERE PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId;
                """, conn, tx))
            {
                periodo.Parameters.AddWithValue("@PeriodoId", periodoId);
                periodo.Parameters.AddWithValue("@EmpresaId", empresaId);
                periodo.Parameters.Add(Decimal("@TipoCambio", tipoCambio, 10, 3));
                periodo.Parameters.Add("@FechaEmision", SqlDbType.Date).Value = fechaEmision.Date;
                await periodo.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task GuardarFilasSunatAsync(int periodoId, int empresaId, IReadOnlyList<Arrendamiento> filas, CancellationToken ct = default)
    {
        await using var conn = await AbrirAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            await ComprobarAbiertoAsync(conn, tx, periodoId, empresaId, ct);

            var nuevas = new List<Arrendamiento>();
            foreach (var f in filas)
            {
                if (f.ArrendamientoId <= 0)
                {
                    nuevas.Add(f);
                    continue;
                }

                await using var cmd = new SqlCommand("""
                    UPDATE dbo.Arrendamiento
                    SET Tienda = @Tienda, Nombre = @Nombre, Piso = @Piso, Documento = @Documento,
                        Moneda = @Moneda, Monto = @Monto, TipoCambio = @TipoCambio,
                        MontoBruto = @MontoBruto, IGV = @IGV, MontoNeto = @MontoNeto, ImpuestoRenta = @ImpuestoRenta,
                        NumeroOrden = @NumeroOrden, FechaPago = @FechaPago, Interes = @Interes,
                        ImportePagado = @ImportePagado
                    WHERE ArrendamientoId = @ArrendamientoId AND PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId;
                    SELECT @@ROWCOUNT;
                    """, conn, tx);
                cmd.Parameters.AddWithValue("@ArrendamientoId", f.ArrendamientoId);
                cmd.Parameters.AddWithValue("@PeriodoId", periodoId);
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                AgregarParametrosFila(cmd, f);
                if ((int)(await cmd.ExecuteScalarAsync(ct))! == 0)
                    throw new InvalidOperationException($"La fila de la tienda {f.Tienda} ya no existe en el período.");
            }

            if (nuevas.Count > 0)
            {
                await using var orden = new SqlCommand(
                    "SELECT ISNULL(MAX(Orden), 0) FROM dbo.Arrendamiento WHERE PeriodoId = @PeriodoId;", conn, tx);
                orden.Parameters.AddWithValue("@PeriodoId", periodoId);
                var siguiente = Convert.ToInt32(await orden.ExecuteScalarAsync(ct));
                foreach (var f in nuevas)
                {
                    f.Orden ??= ++siguiente;
                    f.Estado = "MANUAL";
                }
                await InsertarFilasAsync(conn, tx, periodoId, empresaId, nuevas, ct);
            }

            await tx.CommitAsync(ct);
        }
        catch (SqlException ex) when (ex.Number is 2627 or 2601)
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw new InvalidOperationException("Hay dos filas con la misma tienda en el período.");
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task<int> EliminarFilaAsync(int periodoId, int arrendamientoId, int empresaId, CancellationToken ct = default)
    {
        await using var conn = await AbrirAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            await ComprobarAbiertoAsync(conn, tx, periodoId, empresaId, ct);
            await using var cmd = new SqlCommand("""
                DELETE FROM dbo.Arrendamiento
                WHERE ArrendamientoId = @ArrendamientoId AND PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId;
                SELECT @@ROWCOUNT;
                """, conn, tx);
            cmd.Parameters.AddWithValue("@ArrendamientoId", arrendamientoId);
            cmd.Parameters.AddWithValue("@PeriodoId", periodoId);
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            var filas = (int)(await cmd.ExecuteScalarAsync(ct))!;
            await tx.CommitAsync(ct);
            return filas;
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task<IReadOnlyList<(int Mes, Arrendamiento Fila)>> ListarArrendamientoAnualAsync(
        int empresaId, int anio, CancellationToken ct = default)
    {
        const string sql = """
            SELECT p.Mes,
                   a.ArrendamientoId, a.EmpresaId, a.PeriodoId, a.Reg, a.Tienda, a.Nombre, a.Piso, a.Documento,
                   a.Metraje, a.Upe, a.Moneda, a.Monto, a.TipoCambio, a.Porcentaje, a.MontoBruto, a.IGV,
                   a.MontoNeto, a.ImpuestoRenta, a.NumeroOrden, a.FechaPago, a.Interes, a.ImportePagado,
                   a.Estado, a.FechaCalculo, a.Orden
            FROM dbo.Arrendamiento a
            JOIN dbo.PeriodosImpuesto p ON p.PeriodoId = a.PeriodoId AND p.EmpresaId = a.EmpresaId
            WHERE a.EmpresaId = @EmpresaId AND p.Anio = @Anio
            ORDER BY ISNULL(a.Orden, 2147483647), a.Tienda, p.Mes;
            """;

        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Anio", anio);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<(int, Arrendamiento)>();
        while (await r.ReadAsync(ct))
            list.Add((r.GetInt32(0), MapArrendamiento(r)));
        return list;
    }

    // ── Ayudantes ─────────────────────────────────────────────────────────
    private async Task<SqlConnection> AbrirAsync(CancellationToken ct)
    {
        var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await EsquemaFase2.AsegurarAsync(conn, ct);
        return conn;
    }

    /// <summary>Bloquea el período para la operación y exige que exista y esté abierto.</summary>
    private static async Task ComprobarAbiertoAsync(
        SqlConnection conn, SqlTransaction tx, int periodoId, int empresaId, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT Estado FROM dbo.PeriodosImpuesto WITH (UPDLOCK, HOLDLOCK)
            WHERE PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId;
            """, conn, tx);
        cmd.Parameters.AddWithValue("@PeriodoId", periodoId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        var estado = await cmd.ExecuteScalarAsync(ct) as string
            ?? throw new InvalidOperationException("Periodo no encontrado.");
        if (!string.Equals(estado, "ABIERTO", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("El período está cerrado: ábrelo de nuevo en Periodos para cambiarlo.");
    }

    private static async Task InsertarFilasAsync(
        SqlConnection conn, SqlTransaction tx, int periodoId, int empresaId, IReadOnlyList<Arrendamiento> filas,
        CancellationToken ct)
    {
        if (filas.Count == 0) return;

        // Una sola ida al servidor: con la base remota, insertar fila por fila tardaba segundos.
        var tabla = new DataTable();
        tabla.Columns.Add("EmpresaId", typeof(int));
        tabla.Columns.Add("PeriodoId", typeof(int));
        tabla.Columns.Add("Reg", typeof(int));
        tabla.Columns.Add("Tienda", typeof(string));
        tabla.Columns.Add("Nombre", typeof(string));
        tabla.Columns.Add("Piso", typeof(string));
        tabla.Columns.Add("Documento", typeof(string));
        tabla.Columns.Add("Metraje", typeof(decimal));
        tabla.Columns.Add("Upe", typeof(string));
        tabla.Columns.Add("Moneda", typeof(string));
        tabla.Columns.Add("Monto", typeof(decimal));
        tabla.Columns.Add("TipoCambio", typeof(decimal));
        tabla.Columns.Add("Porcentaje", typeof(decimal));
        tabla.Columns.Add("MontoBruto", typeof(decimal));
        tabla.Columns.Add("IGV", typeof(decimal));
        tabla.Columns.Add("MontoNeto", typeof(decimal));
        tabla.Columns.Add("ImpuestoRenta", typeof(decimal));
        tabla.Columns.Add("NumeroOrden", typeof(string));
        tabla.Columns.Add("FechaPago", typeof(DateTime));
        tabla.Columns.Add("Interes", typeof(decimal));
        tabla.Columns.Add("ImportePagado", typeof(decimal));
        tabla.Columns.Add("Estado", typeof(string));
        tabla.Columns.Add("FechaCalculo", typeof(DateTime));
        tabla.Columns.Add("Orden", typeof(int));

        var ahora = DateTime.UtcNow;
        foreach (var f in filas)
        {
            tabla.Rows.Add(
                empresaId, periodoId, (object?)f.Reg ?? DBNull.Value, Recortar(f.Tienda, 20), Recortar(f.Nombre, 200),
                Recortar(f.Piso, 50), Recortar(f.Documento, 15), (object?)f.Metraje ?? DBNull.Value, Recortar(f.Upe, 30),
                Recortar(f.Moneda, 10), f.Monto, f.TipoCambio, f.Porcentaje, f.MontoBruto, f.IGV, f.MontoNeto,
                f.ImpuestoRenta, Recortar(f.NumeroOrden, 15), (object?)f.FechaPago?.Date ?? DBNull.Value, f.Interes,
                f.ImportePagado, Recortar(f.Estado, 20), ahora, (object?)f.Orden ?? DBNull.Value);
        }

        using var copia = new SqlBulkCopy(conn, SqlBulkCopyOptions.CheckConstraints, tx)
        {
            DestinationTableName = "dbo.Arrendamiento",
            BulkCopyTimeout = 60,
        };
        foreach (DataColumn c in tabla.Columns)
            copia.ColumnMappings.Add(c.ColumnName, c.ColumnName);
        await copia.WriteToServerAsync(tabla, ct);
    }

    private static void AgregarParametrosFila(SqlCommand cmd, Arrendamiento f)
    {
        cmd.Parameters.AddWithValue("@Tienda", Recortar(f.Tienda, 20));
        cmd.Parameters.AddWithValue("@Nombre", Recortar(f.Nombre, 200));
        cmd.Parameters.AddWithValue("@Piso", Recortar(f.Piso, 50));
        cmd.Parameters.AddWithValue("@Documento", Recortar(f.Documento, 15));
        cmd.Parameters.AddWithValue("@Moneda", Recortar(f.Moneda, 10));
        cmd.Parameters.Add(Decimal("@Monto", f.Monto, 12, 2));
        cmd.Parameters.Add(Decimal("@TipoCambio", f.TipoCambio, 10, 3));
        cmd.Parameters.Add(Decimal("@MontoBruto", f.MontoBruto, 12, 2));
        cmd.Parameters.Add(Decimal("@IGV", f.IGV, 12, 2));
        cmd.Parameters.Add(Decimal("@MontoNeto", f.MontoNeto, 12, 2));
        cmd.Parameters.Add(Decimal("@ImpuestoRenta", f.ImpuestoRenta, 12, 2));
        cmd.Parameters.AddWithValue("@NumeroOrden", Recortar(f.NumeroOrden, 15));
        cmd.Parameters.Add("@FechaPago", SqlDbType.Date).Value = (object?)f.FechaPago?.Date ?? DBNull.Value;
        cmd.Parameters.Add(Decimal("@Interes", f.Interes, 12, 2));
        cmd.Parameters.Add(Decimal("@ImportePagado", f.ImportePagado, 12, 2));
    }

    private static SqlParameter Decimal(string nombre, decimal? valor, byte precision, byte escala) =>
        new(nombre, SqlDbType.Decimal) { Precision = precision, Scale = escala, Value = (object?)valor ?? DBNull.Value };

    private static string Recortar(string? texto, int largo)
    {
        var t = (texto ?? string.Empty).Trim();
        return t.Length <= largo ? t : t[..largo];
    }

    // ── Mappers ───────────────────────────────────────────────────────────
    private static ConstanteImpuesto MapConstante(SqlDataReader r) => new()
    {
        ConstanteImpuestoId = r.GetInt32(r.GetOrdinal("ConstanteImpuestoId")),
        EmpresaId           = r.GetInt32(r.GetOrdinal("EmpresaId")),
        PorcentajeRenta     = r.GetDecimal(r.GetOrdinal("PorcentajeRenta")),
        PorcentajeIGV       = r.GetDecimal(r.GetOrdinal("PorcentajeIGV")),
        UIT                 = r.GetDecimal(r.GetOrdinal("UIT")),
        TasaRetencion       = r.GetDecimal(r.GetOrdinal("TasaRetencion")),
        Observacion         = r.GetString(r.GetOrdinal("Observacion")),
        FechaModificacion   = r.GetDateTime(r.GetOrdinal("FechaModificacion")),
    };

    private static PeriodoImpuesto MapPeriodo(SqlDataReader r) => new()
    {
        PeriodoId        = r.GetInt32(r.GetOrdinal("PeriodoId")),
        EmpresaId        = r.GetInt32(r.GetOrdinal("EmpresaId")),
        Anio             = r.GetInt32(r.GetOrdinal("Anio")),
        Mes              = r.GetInt32(r.GetOrdinal("Mes")),
        Descripcion      = r.GetString(r.GetOrdinal("Descripcion")),
        Estado           = r.GetString(r.GetOrdinal("Estado")),
        FechaCreacion    = r.GetDateTime(r.GetOrdinal("FechaCreacion")),
        FechaCierre      = LeerFecha(r, "FechaCierre"),
        FechaVencimiento = LeerFecha(r, "FechaVencimiento"),
        TipoCambio       = r.IsDBNull(r.GetOrdinal("TipoCambio")) ? null : r.GetDecimal(r.GetOrdinal("TipoCambio")),
        FechaEmision     = LeerFecha(r, "FechaEmision"),
    };

    private static Arrendamiento MapArrendamiento(SqlDataReader r) => new()
    {
        ArrendamientoId = r.GetInt32(r.GetOrdinal("ArrendamientoId")),
        EmpresaId       = r.GetInt32(r.GetOrdinal("EmpresaId")),
        PeriodoId       = r.GetInt32(r.GetOrdinal("PeriodoId")),
        Reg             = r.IsDBNull(r.GetOrdinal("Reg")) ? null : r.GetInt32(r.GetOrdinal("Reg")),
        Tienda          = r.GetString(r.GetOrdinal("Tienda")),
        Nombre          = r.GetString(r.GetOrdinal("Nombre")),
        Piso            = r.GetString(r.GetOrdinal("Piso")),
        Documento       = r.GetString(r.GetOrdinal("Documento")),
        Metraje         = r.IsDBNull(r.GetOrdinal("Metraje")) ? null : r.GetDecimal(r.GetOrdinal("Metraje")),
        Upe             = r.GetString(r.GetOrdinal("Upe")),
        Moneda          = r.GetString(r.GetOrdinal("Moneda")),
        Monto           = r.GetDecimal(r.GetOrdinal("Monto")),
        TipoCambio      = r.GetDecimal(r.GetOrdinal("TipoCambio")),
        Porcentaje      = r.GetDecimal(r.GetOrdinal("Porcentaje")),
        MontoBruto      = r.GetDecimal(r.GetOrdinal("MontoBruto")),
        IGV             = r.GetDecimal(r.GetOrdinal("IGV")),
        MontoNeto       = r.GetDecimal(r.GetOrdinal("MontoNeto")),
        ImpuestoRenta   = r.GetDecimal(r.GetOrdinal("ImpuestoRenta")),
        NumeroOrden     = r.GetString(r.GetOrdinal("NumeroOrden")),
        FechaPago       = LeerFecha(r, "FechaPago"),
        Interes         = r.GetDecimal(r.GetOrdinal("Interes")),
        ImportePagado   = r.GetDecimal(r.GetOrdinal("ImportePagado")),
        Estado          = r.GetString(r.GetOrdinal("Estado")),
        FechaCalculo    = r.GetDateTime(r.GetOrdinal("FechaCalculo")),
        Orden           = r.IsDBNull(r.GetOrdinal("Orden")) ? null : r.GetInt32(r.GetOrdinal("Orden")),
    };

    private static DateTime? LeerFecha(SqlDataReader r, string columna)
    {
        var i = r.GetOrdinal(columna);
        return r.IsDBNull(i) ? null : r.GetDateTime(i);
    }
}
