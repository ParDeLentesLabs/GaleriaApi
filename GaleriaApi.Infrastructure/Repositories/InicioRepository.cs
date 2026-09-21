using System.Data;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>Consultas de solo lectura para el tablero de inicio.</summary>
public sealed class InicioRepository : BaseRepository, IInicioRepository
{
    public InicioRepository(IConfiguration configuration) : base(configuration) { }

    // Contrato vigente = el padrón en ACTUAL, no borrado, activo y no libre (como Impuestos y FoxPro).
    private const string SqlContratoActual = """
        p.EmpresaId = @EmpresaId
          AND ISNULL(p.BorradoLogico, 0) = 0
          AND ISNULL(p.Activo, 'S') <> 'N'
          AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) = 'ACTUAL'
          AND LEN(LTRIM(RTRIM(ISNULL(p.Libre, '')))) = 0
        """;

    public async Task<OcupacionInicio> ObtenerOcupacionAsync(int empresaId, DateTime hoy, CancellationToken ct = default)
    {
        var sql = $"""
            SELECT
                (SELECT COUNT(*) FROM dbo.Tienda t
                 WHERE t.EmpresaId = @EmpresaId AND ISNULL(t.Activo, 'S') <> 'N') AS Tiendas,
                (SELECT COUNT(DISTINCT LTRIM(RTRIM(p.Puesto))) FROM dbo.Padron p
                 WHERE {SqlContratoActual}) AS Ocupadas,
                (SELECT COUNT(*) FROM dbo.Padron p
                 WHERE {SqlContratoActual} AND p.FechaFin IS NOT NULL AND p.FechaFin < @Hoy) AS Vencidos;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.Add("@Hoy", SqlDbType.Date).Value = hoy.Date;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return new OcupacionInicio(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2));
    }

    public async Task<AvanceMesInicio> ObtenerAvanceMesAsync(
        int empresaId, int anio, int mes, DateTime hoy, CancellationToken ct = default)
    {
        var sql = $"""
            DECLARE @Inicio date = DATEFROMPARTS(@Anio, @Mes, 1);
            DECLARE @Fin date = EOMONTH(@Inicio);
            DECLARE @Anterior date = DATEADD(month, -1, @Inicio);

            -- 1. Contratos vigentes en el mes y cuántos ya tienen su cuota de alquiler del mes.
            ;WITH vigentes AS (
                SELECT p.Reg
                FROM dbo.Padron p
                WHERE {SqlContratoActual}
                  AND (p.FechaInicio IS NULL OR p.FechaInicio <= @Fin)
                  AND (p.FechaFin IS NULL OR p.FechaFin >= @Inicio)
            )
            SELECT
                (SELECT COUNT(*) FROM vigentes) AS Vigentes,
                (SELECT COUNT(*) FROM vigentes v
                 WHERE EXISTS (SELECT 1 FROM dbo.Movimiento m
                               WHERE m.EmpresaId = @EmpresaId AND m.Op = 'I' AND m.Serie IS NULL
                                 AND m.FechaAnu IS NULL AND m.Reg = v.Reg
                                 AND UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))) = 'ALQUILER'
                                 AND m.Anno = @Anio AND TRY_CAST(m.Mes AS int) = @Mes)) AS ConCuota;

            -- 2. Tiendas con la energía (E004/LUZ) y el mantenimiento (E006/VA002) del mes.
            SELECT
                (SELECT COUNT(DISTINCT LTRIM(RTRIM(c.Puesto))) FROM dbo.CtaCte c
                 WHERE c.EmpresaId = @EmpresaId AND UPPER(LTRIM(RTRIM(ISNULL(c.CConcepto, '')))) IN ('E004', 'LUZ')
                   AND c.Anno = @Anio AND TRY_CAST(c.Mes AS int) = @Mes) AS Energia,
                (SELECT COUNT(DISTINCT LTRIM(RTRIM(c.Puesto))) FROM dbo.CtaCte c
                 WHERE c.EmpresaId = @EmpresaId AND UPPER(LTRIM(RTRIM(ISNULL(c.CConcepto, '')))) IN ('E006', 'VA002')
                   AND c.Anno = @Anio AND TRY_CAST(c.Mes AS int) = @Mes) AS Mantenimiento;

            -- 3. Tipo de cambio: el de hoy o el último registrado.
            SELECT TOP 1 Fecha, Compra, Venta
            FROM dbo.TipoCambioSunat
            WHERE Fecha <= @Hoy
            ORDER BY Fecha DESC;

            -- 4. Impuesto de arrendamiento del mes anterior (se declara y paga en este).
            SELECT TOP 1 p.Estado, p.FechaVencimiento,
                   (SELECT COUNT(*) FROM dbo.Arrendamiento a WHERE a.PeriodoId = p.PeriodoId) AS Filas,
                   (SELECT COUNT(*) FROM dbo.Arrendamiento a
                    WHERE a.PeriodoId = p.PeriodoId
                      AND (LEN(LTRIM(RTRIM(ISNULL(a.NumeroOrden, '')))) > 0 OR a.FechaPago IS NOT NULL)) AS Pagadas
            FROM dbo.PeriodosImpuesto p
            WHERE p.EmpresaId = @EmpresaId AND p.Anio = YEAR(@Anterior) AND p.Mes = MONTH(@Anterior);
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        // Las columnas de pagos a SUNAT (migración 031) pueden no existir todavía en una base nueva.
        await EsquemaFase2.AsegurarAsync(conn, ct);

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Anio", anio);
        cmd.Parameters.AddWithValue("@Mes", mes);
        cmd.Parameters.Add("@Hoy", SqlDbType.Date).Value = hoy.Date;
        await using var r = await cmd.ExecuteReaderAsync(ct);

        await r.ReadAsync(ct);
        var vigentes = r.GetInt32(0);
        var conCuota = r.GetInt32(1);

        await r.NextResultAsync(ct);
        await r.ReadAsync(ct);
        var energia = r.GetInt32(0);
        var mantenimiento = r.GetInt32(1);

        DateTime? tcFecha = null;
        decimal? tcCompra = null, tcVenta = null;
        await r.NextResultAsync(ct);
        if (await r.ReadAsync(ct))
        {
            tcFecha = r.GetDateTime(0);
            tcCompra = r.IsDBNull(1) ? null : r.GetDecimal(1);
            tcVenta = r.IsDBNull(2) ? null : r.GetDecimal(2);
        }

        var avance = new AvanceMesInicio
        {
            ContratosVigentes = vigentes,
            ConCuotaAlquiler = conCuota,
            TiendasEnergia = energia,
            TiendasMantenimiento = mantenimiento,
            TipoCambioFecha = tcFecha,
            TipoCambioCompra = tcCompra,
            TipoCambioVenta = tcVenta,
        };

        await r.NextResultAsync(ct);
        if (await r.ReadAsync(ct))
        {
            avance = avance with
            {
                ImpuestoPeriodoExiste = true,
                ImpuestoEstado = r.GetString(0),
                ImpuestoVencimiento = r.IsDBNull(1) ? null : r.GetDateTime(1),
                ImpuestoFilas = r.GetInt32(2),
                ImpuestoPagadas = r.GetInt32(3),
            };
        }

        return avance;
    }
}
