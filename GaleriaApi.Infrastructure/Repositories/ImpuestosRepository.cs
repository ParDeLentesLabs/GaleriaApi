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

    public async Task GenerarArrendamientoAsync(int periodoId, int empresaId, decimal porcentajeRenta, CancellationToken ct = default)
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

        // Recalcular arrendamiento desde movimientos de cobro del periodo
        var genSql = $"""
            -- Eliminar cálculo previo del periodo
            DELETE FROM dbo.Arrendamiento WHERE PeriodoId = @PeriodoId AND EmpresaId = @EmpresaId;

            -- Insertar nuevo cálculo desde movimientos de alquiler activos del periodo
            INSERT INTO dbo.Arrendamiento
                (EmpresaId, PeriodoId, Tienda, Nombre, Piso, MontoBruto, IGV, MontoNeto, ImpuestoRenta, Estado, FechaCalculo)
            SELECT
                m.EmpresaId,
                @PeriodoId,
                m.Codigo                                                       AS Tienda,
                MAX(ISNULL(p.Nombre,''))                                       AS Nombre,
                MAX(ISNULL(m.Piso,''))                                         AS Piso,
                SUM(ISNULL(m.MontoS,0) + ISNULL(m.Soles,0))                   AS MontoBruto,
                SUM((ISNULL(m.MontoS,0) + ISNULL(m.Soles,0)) * @IGVRate)      AS IGV,
                SUM((ISNULL(m.MontoS,0) + ISNULL(m.Soles,0)) / (1 + @IGVRate)) AS MontoNeto,
                SUM((ISNULL(m.MontoS,0) + ISNULL(m.Soles,0)) * @RentaRate)    AS ImpuestoRenta,
                'CALCULADO',
                GETUTCDATE()
            FROM dbo.Movimiento m
            LEFT JOIN dbo.PadronActivo p
                ON p.EmpresaId = m.EmpresaId
               AND LTRIM(RTRIM(p.Puesto)) = LTRIM(RTRIM(m.Codigo))
               AND ISNULL(p.Activo,'S') <> 'N'
            WHERE m.EmpresaId = @EmpresaId
              AND m.Op = 'I'
              AND (m.Estado IS NULL OR m.Estado = 1)
              AND UPPER(ISNULL(m.Grupo,'')) LIKE '%ALQ%'
              AND YEAR(m.Fecha) = @Anio
              AND MONTH(m.Fecha) = @Mes
            GROUP BY m.EmpresaId, m.Codigo;
            """;

        decimal igvRate   = 0.18m;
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
        const string sql = """
            SELECT DISTINCT YEAR(Fecha) AS Anio, MONTH(Fecha) AS Mes
            FROM dbo.Movimiento
            WHERE EmpresaId = @EmpresaId
              AND Op = 'I'
              AND (Estado IS NULL OR Estado = 1)
              AND UPPER(ISNULL(Grupo,'')) LIKE '%ALQ%'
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
