using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class ImpuestosRepository : BaseRepository, IImpuestosRepository
{
    public ImpuestosRepository(IConfiguration configuration) : base(configuration) { }

    // ── Constantes impuesto ───────────────────────────────────────────────
    public async Task<ConstanteImpuesto?> ObtenerConstantesAsync(int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT ConstanteImpuestoId, EmpresaId, PorcentajeRenta, PorcentajeIGV,
                   UIT, TasaRetencion, Observacion, FechaModificacion
            FROM dbo.ConstantesImpuesto
            WHERE EmpresaId = @EmpresaId;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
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

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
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
        const string sql = """
            SELECT PeriodoId, EmpresaId, Anio, Mes, Descripcion, Estado, FechaCreacion, FechaCierre
            FROM dbo.PeriodosImpuesto
            WHERE EmpresaId = @EmpresaId
            ORDER BY Anio DESC, Mes DESC;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<PeriodoImpuesto>();
        while (await r.ReadAsync(ct))
            list.Add(MapPeriodo(r));
        return list;
    }

    public async Task<PeriodoImpuesto?> ObtenerPeriodoAsync(int empresaId, int anio, int mes, CancellationToken ct = default)
    {
        const string sql = """
            SELECT PeriodoId, EmpresaId, Anio, Mes, Descripcion, Estado, FechaCreacion, FechaCierre
            FROM dbo.PeriodosImpuesto
            WHERE EmpresaId = @EmpresaId AND Anio = @Anio AND Mes = @Mes;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Anio", anio);
        cmd.Parameters.AddWithValue("@Mes", mes);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? MapPeriodo(r) : null;
    }

    public async Task<int> InsertarPeriodoAsync(PeriodoImpuesto periodo, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO dbo.PeriodosImpuesto (EmpresaId, Anio, Mes, Descripcion, Estado)
            VALUES (@EmpresaId, @Anio, @Mes, @Descripcion, 'ABIERTO');
            SELECT CAST(SCOPE_IDENTITY() AS int);
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId",   periodo.EmpresaId);
        cmd.Parameters.AddWithValue("@Anio",         periodo.Anio);
        cmd.Parameters.AddWithValue("@Mes",          periodo.Mes);
        cmd.Parameters.AddWithValue("@Descripcion",  periodo.Descripcion);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    public async Task<int> CerrarPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            UPDATE dbo.PeriodosImpuesto
            SET Estado = 'CERRADO', FechaCierre = GETUTCDATE()
            WHERE PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId AND Estado = 'ABIERTO';
            SELECT @@ROWCOUNT;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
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

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@PeriodoId", periodoId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    // ── Arrendamiento ────────────────────────────────────────────────────
    public async Task<IReadOnlyList<Arrendamiento>> ListarArrendamientoAsync(int periodoId, int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT ArrendamientoId, EmpresaId, PeriodoId, Tienda, Nombre, Piso,
                   MontoBruto, IGV, MontoNeto, ImpuestoRenta, Estado, FechaCalculo
            FROM dbo.Arrendamiento
            WHERE PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId
            ORDER BY Piso, Tienda;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@PeriodoId", periodoId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<Arrendamiento>();
        while (await r.ReadAsync(ct))
            list.Add(MapArrendamiento(r));
        return list;
    }

    public async Task GenerarArrendamientoAsync(int periodoId, int empresaId, decimal porcentajeRenta, decimal porcentajeIGV, CancellationToken ct = default)
    {
        // Obtener datos del periodo para filtrar por mes/año
        const string periodoSql = "SELECT Anio, Mes FROM dbo.PeriodosImpuesto WHERE PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId;";
        int anio, mes;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using (var pcmd = new SqlCommand(periodoSql, conn))
        {
            pcmd.Parameters.AddWithValue("@PeriodoId", periodoId);
            pcmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            await using var pr = await pcmd.ExecuteReaderAsync(ct);
            if (!await pr.ReadAsync(ct)) throw new InvalidOperationException("Periodo no encontrado.");
            anio = pr.GetInt32(0);
            mes  = pr.GetInt32(1);
        }

        // Base imponible = alquiler DEVENGADO del periodo por tienda (renta de 1ra categoría se declara
        // por el mes que corresponde al alquiler, se haya cobrado o no), expresado en soles:
        //  - cuotas de alquiler del sistema web: dbo.Movimiento con Op='I', sin Serie, Mes/Anno del periodo
        //    (pendientes o pagadas; los recibos con Serie NO se suman para no duplicar el cobro);
        //  - cargos históricos del sistema anterior: dbo.CtaCte (Grupo ALQUILER, Mes/Anno), solo para
        //    tiendas que no tienen cuotas web en ese periodo;
        //  - alquileres en dólares: se convierten con el tipo de cambio SUNAT (compra) de la última fecha
        //    disponible hasta el fin del periodo (o el TC guardado en la cuota si existe).
        // IGV incluido en el alquiler: Neto = Bruto / (1 + IGV%), IGV = Bruto - Neto; Renta = Neto x %Renta.
        // Persona natural (1ra categoría) => IGV% = 0 en Constantes, con lo que Neto = Bruto.
        const string genSql = """
            DELETE FROM dbo.Arrendamiento WHERE PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId;

            DECLARE @FinPeriodo date = EOMONTH(DATEFROMPARTS(@Anio, @Mes, 1));
            DECLARE @TC decimal(18,4) =
                (SELECT TOP 1 Compra FROM dbo.TipoCambioSunat WHERE Fecha <= @FinPeriodo ORDER BY Fecha DESC);
            IF @TC IS NULL
                SET @TC = (SELECT TOP 1 Compra FROM dbo.TipoCambioSunat ORDER BY Fecha DESC);
            SET @TC = ISNULL(@TC, 0);

            ;WITH cuotas AS (
                SELECT LTRIM(RTRIM(m.Codigo)) AS Tienda,
                       ISNULL(m.Piso,'')      AS Piso,
                       CASE WHEN UPPER(ISNULL(m.Moneda,'SOLES')) IN ('SOLES','MN','S/','S','PEN')
                            THEN ISNULL(m.MontoS, 0)
                            ELSE ISNULL(NULLIF(m.MontoD,0), ISNULL(m.MontoS,0)) * ISNULL(NULLIF(m.TC,0), @TC)
                       END AS MontoSoles,
                       CASE WHEN UPPER(ISNULL(m.Moneda,'SOLES')) IN ('SOLES','MN','S/','S','PEN') THEN 0 ELSE 1 END AS EsDolar
                FROM dbo.Movimiento m
                WHERE m.EmpresaId = @EmpresaId
                  AND m.Op = 'I'
                  AND m.Serie IS NULL
                  AND m.FechaAnu IS NULL
                  AND UPPER(ISNULL(m.Grupo,'')) LIKE '%ALQ%'
                  AND m.Anno = @Anio
                  AND TRY_CAST(m.Mes AS int) = @Mes
            ),
            historicos AS (
                SELECT LTRIM(RTRIM(c.Puesto)) AS Tienda,
                       ISNULL(c.Piso,'')      AS Piso,
                       CASE WHEN UPPER(ISNULL(c.Moneda,'MN')) IN ('SOLES','MN','S/','S','PEN')
                            THEN ISNULL(c.MontoD, 0)
                            ELSE ISNULL(c.MontoD, 0) * @TC
                       END AS MontoSoles,
                       CASE WHEN UPPER(ISNULL(c.Moneda,'MN')) IN ('SOLES','MN','S/','S','PEN') THEN 0 ELSE 1 END AS EsDolar
                FROM dbo.CtaCte c
                WHERE c.EmpresaId = @EmpresaId
                  AND UPPER(ISNULL(c.Grupo,'')) LIKE '%ALQ%'
                  AND c.Anno = @Anio
                  AND TRY_CAST(c.Mes AS int) = @Mes
                  AND NOT EXISTS (SELECT 1 FROM cuotas q WHERE q.Tienda = LTRIM(RTRIM(c.Puesto)))
            ),
            base AS (
                SELECT Tienda, Piso, MontoSoles, EsDolar FROM cuotas
                UNION ALL
                SELECT Tienda, Piso, MontoSoles, EsDolar FROM historicos
            ),
            porTienda AS (
                SELECT b.Tienda,
                       MAX(b.Piso)      AS Piso,
                       SUM(b.MontoSoles) AS Bruto,
                       MAX(b.EsDolar)   AS EsDolar
                FROM base b
                GROUP BY b.Tienda
            )
            INSERT INTO dbo.Arrendamiento
                (EmpresaId, PeriodoId, Tienda, Nombre, Piso, MontoBruto, IGV, MontoNeto, ImpuestoRenta, Estado, FechaCalculo)
            SELECT
                @EmpresaId,
                @PeriodoId,
                t.Tienda,
                ISNULL(p.Nombre, '')                                                   AS Nombre,
                ISNULL(NULLIF(t.Piso,''), ISNULL(p.PisoTexto,''))                      AS Piso,
                ROUND(t.Bruto, 2)                                                      AS MontoBruto,
                ROUND(t.Bruto - t.Bruto / (1 + @IGVRate), 2)                           AS IGV,
                ROUND(t.Bruto / (1 + @IGVRate), 2)                                     AS MontoNeto,
                ROUND(t.Bruto / (1 + @IGVRate) * @RentaRate, 2)                        AS ImpuestoRenta,
                CASE WHEN t.EsDolar = 1 AND @TC = 0 THEN 'SIN TIPO DE CAMBIO' ELSE 'CALCULADO' END,
                GETUTCDATE()
            FROM porTienda t
            OUTER APPLY (
                SELECT MAX(pa.Nombre) AS Nombre, MAX(pa.PisoTexto) AS PisoTexto
                FROM dbo.PadronActivo pa
                WHERE pa.EmpresaId = @EmpresaId
                  AND LTRIM(RTRIM(pa.Puesto)) = t.Tienda
                  AND ISNULL(pa.Activo,'S') <> 'N'
            ) p;
            """;

        decimal igvRate   = porcentajeIGV   / 100m;
        decimal rentaRate = porcentajeRenta / 100m;

        await using var cmd = new SqlCommand(genSql, conn);
        cmd.Parameters.AddWithValue("@PeriodoId", periodoId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Anio",      anio);
        cmd.Parameters.AddWithValue("@Mes",       mes);
        cmd.Parameters.AddWithValue("@IGVRate",   igvRate);
        cmd.Parameters.AddWithValue("@RentaRate", rentaRate);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<decimal> ObtenerTotalImpuestoPeriodoAsync(int periodoId, int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT ISNULL(SUM(ImpuestoRenta), 0)
            FROM dbo.Arrendamiento
            WHERE PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@PeriodoId", periodoId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        return (decimal)(await cmd.ExecuteScalarAsync(ct))!;
    }

    public async Task<IReadOnlyList<(int Anio, int Mes)>> ListarMesesConMovimientoAsync(int empresaId, CancellationToken ct = default)
    {
        // Meses con alquiler devengado: cuotas web (Movimiento sin Serie) y cargos históricos (CtaCte),
        // por su Mes/Anno, no por la fecha de cobro.
        const string sql = """
            SELECT Anio, Mes FROM (
                SELECT DISTINCT Anno AS Anio, TRY_CAST(Mes AS int) AS Mes
                FROM dbo.Movimiento
                WHERE EmpresaId = @EmpresaId
                  AND Op = 'I'
                  AND Serie IS NULL
                  AND FechaAnu IS NULL
                  AND UPPER(ISNULL(Grupo,'')) LIKE '%ALQ%'
                UNION
                SELECT DISTINCT Anno, TRY_CAST(Mes AS int)
                FROM dbo.CtaCte
                WHERE EmpresaId = @EmpresaId
                  AND UPPER(ISNULL(Grupo,'')) LIKE '%ALQ%'
            ) x
            WHERE Anio IS NOT NULL AND Mes BETWEEN 1 AND 12
            ORDER BY Anio, Mes;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<(int, int)>();
        while (await r.ReadAsync(ct))
            list.Add((r.GetInt32(0), r.GetInt32(1)));
        return list;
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
        PeriodoId     = r.GetInt32(r.GetOrdinal("PeriodoId")),
        EmpresaId     = r.GetInt32(r.GetOrdinal("EmpresaId")),
        Anio          = r.GetInt32(r.GetOrdinal("Anio")),
        Mes           = r.GetInt32(r.GetOrdinal("Mes")),
        Descripcion   = r.GetString(r.GetOrdinal("Descripcion")),
        Estado        = r.GetString(r.GetOrdinal("Estado")),
        FechaCreacion = r.GetDateTime(r.GetOrdinal("FechaCreacion")),
        FechaCierre   = r.IsDBNull(r.GetOrdinal("FechaCierre")) ? null : r.GetDateTime(r.GetOrdinal("FechaCierre")),
    };

    private static Arrendamiento MapArrendamiento(SqlDataReader r) => new()
    {
        ArrendamientoId = r.GetInt32(r.GetOrdinal("ArrendamientoId")),
        EmpresaId       = r.GetInt32(r.GetOrdinal("EmpresaId")),
        PeriodoId       = r.GetInt32(r.GetOrdinal("PeriodoId")),
        Tienda          = r.GetString(r.GetOrdinal("Tienda")),
        Nombre          = r.GetString(r.GetOrdinal("Nombre")),
        Piso            = r.GetString(r.GetOrdinal("Piso")),
        MontoBruto      = r.GetDecimal(r.GetOrdinal("MontoBruto")),
        IGV             = r.GetDecimal(r.GetOrdinal("IGV")),
        MontoNeto       = r.GetDecimal(r.GetOrdinal("MontoNeto")),
        ImpuestoRenta   = r.GetDecimal(r.GetOrdinal("ImpuestoRenta")),
        Estado          = r.GetString(r.GetOrdinal("Estado")),
        FechaCalculo    = r.GetDateTime(r.GetOrdinal("FechaCalculo")),
    };
}
