using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>
/// Cuadro de Recibos de Mantenimiento (FoxPro cuadro_x): para un mes, cada contrato activo con sus
/// cargos del mes por concepto, lo cargado antes, lo cobrado y lo que falta. Los cargos salen de
/// CtaCte (que tiene el código del concepto, como FoxPro) y se concilian con las cuotas de la web,
/// que son las que reciben los pagos y los descuentos (<see cref="CuadroMantenimiento"/>).
/// </summary>
public sealed class RecibosMantenimientoRepository : BaseRepository, IRecibosMantenimientoRepository
{
    /// <summary>Orden de las columnas: mantenimiento, energía y agua primero, como el aviso de FoxPro.</summary>
    private static readonly string[] OrdenColumnas = ["E006", "E004", "AGUA", "E002", "E005", "E003"];

    public RecibosMantenimientoRepository(IConfiguration configuration) : base(configuration)
    {
    }

    public async Task<CuadroMantenimientoResultado> ObtenerCuadroAsync(
        int empresaId, int mes, int anno, CancellationToken cancellationToken = default)
    {
        var sql = $"""
            SET NOCOUNT ON;
            IF OBJECT_ID('tempdb..#c') IS NOT NULL DROP TABLE #c;

            SELECT p.PadronId,
                   LTRIM(RTRIM(p.Puesto))                                                        AS Tienda,
                   p.Reg,
                   COALESCE(NULLIF(LTRIM(RTRIM(i.Nombre)), ''), LTRIM(RTRIM(p.Nombre)), '')     AS Nombre,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.PisoTexto)), ''), NULLIF(LTRIM(RTRIM(pi.Nombre)), '')) AS Piso,
                   pi.Numero                                                                     AS PisoOrden,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.DNI)), ''), NULLIF(LTRIM(RTRIM(i.Dni)), ''))   AS Dni,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.RUC)), ''), NULLIF(LTRIM(RTRIM(i.Ruc)), ''))   AS Ruc,
                   p.InquilinoId,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.RepresentanteLegal)), ''),
                            NULLIF(LTRIM(RTRIM(i.RepresentanteLegal)), ''))                      AS RepresentanteLegal,
                   NULLIF(LTRIM(RTRIM(p.Situacion)), '')                                         AS Situacion,
                   CAST(ISNULL(p.LecturaAnterior, 0) AS decimal(18,2))                           AS LecturaAnterior,
                   CAST(ISNULL(p.LecturaActual, 0) AS decimal(18,2))                             AS LecturaActual,
                   CAST(ISNULL(p.Consumo, 0) AS decimal(18,2))                                   AS Consumo
            INTO #c
            FROM dbo.Padron p
            LEFT JOIN dbo.Piso pi ON pi.PisoId = p.PisoId
            LEFT JOIN dbo.Inquilino i ON i.InquilinoId = p.InquilinoId
            WHERE p.EmpresaId = @EmpresaId
              AND p.BorradoLogico = 0
              AND ISNULL(p.Activo, '') <> 'N'
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Nombre, '')))) <> 'LIBRE'
              AND UPPER(LTRIM(RTRIM(ISNULL(p.EstadoContrato, '')))) NOT IN ('LIBRE', 'ANULADO');

            -- 1. Contratos
            SELECT PadronId, Tienda, Reg, Nombre, Piso, PisoOrden, Dni, Ruc, InquilinoId, RepresentanteLegal,
                   Situacion, LecturaAnterior, LecturaActual, Consumo
            FROM #c;

            -- 2. Cargos de mantenimiento de CtaCte hasta el mes
            SELECT c.PadronId, cc.CtaCteId,
                   NULLIF(LTRIM(RTRIM(cc.CConcepto)), ''),
                   NULLIF(LTRIM(RTRIM(cc.Concepto)), ''),
                   TRY_CAST(cc.Mes AS int), cc.Anno,
                   CAST(ISNULL(cc.MontoD, 0) AS decimal(18,2)),
                   cc.FechaVen, cc.Hasta
            FROM #c c
            JOIN dbo.CtaCte cc
              ON cc.EmpresaId = @EmpresaId AND cc.Reg = c.Reg AND LTRIM(RTRIM(cc.Puesto)) = c.Tienda
            WHERE UPPER(LTRIM(RTRIM(ISNULL(cc.Grupo, '')))) = 'MANTENIMIENTO'
              AND TRY_CAST(cc.Mes AS int) IS NOT NULL AND cc.Anno IS NOT NULL
              AND cc.Anno * 100 + TRY_CAST(cc.Mes AS int) <= @Periodo;

            -- 3. Cuotas de mantenimiento hasta el mes, con lo pagado y lo descontado
            SELECT c.PadronId, m.MovimientoId,
                   NULLIF(LTRIM(RTRIM(m.Concepto)), ''),
                   TRY_CAST(m.Mes AS int), m.Anno,
                   CAST({SqlMontos.Cuota("m")} AS decimal(18,2)),
                   CAST(ISNULL(dc.Descuento, 0) AS decimal(18,2)),
                   CAST(ISNULL(pc.Pagado, 0) AS decimal(18,2)),
                   CAST(CASE WHEN ISNULL(m.Estado, 0) = 1 THEN 1 ELSE 0 END AS bit),
                   COALESCE(m.FechaVen1, m.Fecha)
            FROM #c c
            JOIN dbo.Movimiento m
              ON m.EmpresaId = @EmpresaId AND m.Reg = c.Reg AND LTRIM(RTRIM(m.Codigo)) = c.Tienda
            OUTER APPLY (
                SELECT SUM(x.Monto) AS Pagado FROM dbo.PagoCuota x
                WHERE x.EmpresaId = m.EmpresaId AND x.CuotaId = m.MovimientoId AND x.Anulado = 0
            ) pc
            OUTER APPLY (
                SELECT SUM(x.Descuento) AS Descuento FROM dbo.DescuentoCuota x
                WHERE x.EmpresaId = m.EmpresaId AND x.CuotaId = m.MovimientoId AND x.Anulado = 0
            ) dc
            WHERE m.Op = 'I' AND m.Serie IS NULL AND m.Mes IS NOT NULL AND m.FechaAnu IS NULL
              AND UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))) = 'MANTENIMIENTO'
              AND TRY_CAST(m.Mes AS int) IS NOT NULL AND m.Anno IS NOT NULL
              AND m.Anno * 100 + TRY_CAST(m.Mes AS int) <= @Periodo;

            -- 4. Cobros de mantenimiento que no quedaron aplicados a ninguna cuota
            SELECT c.PadronId, CAST(SUM(ISNULL(r.MontoS, 0) - ISNULL(a.Asignado, 0)) AS decimal(18,2))
            FROM #c c
            JOIN dbo.Movimiento r
              ON r.EmpresaId = @EmpresaId AND r.Reg = c.Reg AND LTRIM(RTRIM(r.Codigo)) = c.Tienda
            OUTER APPLY (
                SELECT SUM(x.Monto) AS Asignado FROM dbo.PagoCuota x
                WHERE x.EmpresaId = r.EmpresaId AND x.ReciboId = r.MovimientoId AND x.Anulado = 0
            ) a
            WHERE r.Op = 'I' AND r.Serie IS NOT NULL AND ISNULL(r.Estado, 0) = 1
              AND UPPER(LTRIM(RTRIM(ISNULL(r.Grupo, '')))) = 'MANTENIMIENTO'
            GROUP BY c.PadronId;

            -- 5. Nombres de los conceptos de mantenimiento (plan de cuentas)
            SELECT LTRIM(RTRIM(Codigo)),
                   COALESCE(NULLIF(LTRIM(RTRIM(Cuenta)), ''), NULLIF(LTRIM(RTRIM(Descripcion)), ''), LTRIM(RTRIM(Codigo)))
            FROM dbo.ConceptoEgreso
            WHERE EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(ISNULL(Grupo, '')))) = 'MANTENIMIENTO';

            DROP TABLE #c;
            """;

        var contratos = new List<FilaCuadro>();
        var cargos = new Dictionary<int, List<CargoMantenimiento>>();
        var cuotas = new Dictionary<int, List<CuotaMantenimiento>>();
        var libres = new Dictionary<int, decimal>();
        var catalogo = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        await using (var conn = CreateConnection())
        {
            await conn.OpenAsync(cancellationToken);
            await EsquemaDescuentos.AsegurarAsync(conn, cancellationToken);

            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 90 };
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@Periodo", anno * 100 + mes);

            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                contratos.Add(new FilaCuadro
                {
                    PadronId = r.GetInt32(0),
                    Tienda = r.GetString(1),
                    Reg = r.IsDBNull(2) ? 0 : r.GetInt32(2),
                    Nombre = r.GetString(3),
                    Piso = r.IsDBNull(4) ? null : r.GetString(4),
                    PisoOrden = r.IsDBNull(5) ? null : r.GetInt32(5),
                    Dni = r.IsDBNull(6) ? null : r.GetString(6),
                    Ruc = r.IsDBNull(7) ? null : r.GetString(7),
                    InquilinoId = r.IsDBNull(8) ? null : r.GetInt32(8),
                    RepresentanteLegal = r.IsDBNull(9) ? null : r.GetString(9),
                    Situacion = r.IsDBNull(10) ? null : r.GetString(10),
                    LecturaAnterior = r.GetDecimal(11),
                    LecturaActual = r.GetDecimal(12),
                    Consumo = r.GetDecimal(13),
                });
            }

            await r.NextResultAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                var id = r.GetInt32(0);
                if (!cargos.TryGetValue(id, out var lista))
                {
                    cargos[id] = lista = [];
                }

                lista.Add(new CargoMantenimiento(
                    Id: r.GetInt32(1),
                    Codigo: r.IsDBNull(2) ? null : r.GetString(2),
                    Concepto: r.IsDBNull(3) ? null : r.GetString(3),
                    Mes: r.GetInt32(4),
                    Anno: r.GetInt32(5),
                    Importe: r.GetDecimal(6),
                    Vence: r.IsDBNull(7) ? null : r.GetDateTime(7),
                    Hasta: r.IsDBNull(8) ? null : r.GetDateTime(8)));
            }

            await r.NextResultAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                var id = r.GetInt32(0);
                if (!cuotas.TryGetValue(id, out var lista))
                {
                    cuotas[id] = lista = [];
                }

                lista.Add(new CuotaMantenimiento(
                    Id: r.GetInt32(1),
                    Concepto: r.IsDBNull(2) ? null : r.GetString(2),
                    Mes: r.GetInt32(3),
                    Anno: r.GetInt32(4),
                    ImporteNeto: r.GetDecimal(5),
                    Descuento: r.GetDecimal(6),
                    Pagado: r.GetDecimal(7),
                    Cancelada: r.GetBoolean(8),
                    Vence: r.IsDBNull(9) ? null : r.GetDateTime(9)));
            }

            await r.NextResultAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                libres[r.GetInt32(0)] = r.GetDecimal(1);
            }

            await r.NextResultAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                catalogo[r.GetString(0)] = r.GetString(1);
            }
        }

        // Nombre del concepto → código, para las cuotas que no tienen su línea de CtaCte.
        var codigoPorNombre = catalogo
            .GroupBy(kv => CuadroMantenimiento.Normalizar(kv.Value))
            .ToDictionary(g => g.Key, g => g.First().Key);
        string? CodigoDe(string? nombre) =>
            codigoPorNombre.TryGetValue(CuadroMantenimiento.Normalizar(nombre), out var cod) ? cod : null;

        var filas = new List<FilaCuadro>();
        var columnas = new Dictionary<string, ConceptoCuadro>();
        foreach (var contrato in contratos)
        {
            var conciliados = CuadroMantenimiento.Conciliar(
                cargos.TryGetValue(contrato.PadronId, out var cs) ? cs : [],
                cuotas.TryGetValue(contrato.PadronId, out var qs) ? qs : [],
                libres.TryGetValue(contrato.PadronId, out var l) ? l : 0m,
                CodigoDe);

            var fila = CuadroMantenimiento.Fila(conciliados, mes, anno);
            if (!fila.TieneCargoMes && fila.PorCobrar <= DistribucionPagoCuotas.Tolerancia)
            {
                continue;
            }

            foreach (var cargo in conciliados.Where(c => c.Mes == mes && c.Anno == anno))
            {
                if (columnas.ContainsKey(cargo.Clave))
                {
                    continue;
                }

                var codigo = cargo.Codigo is null ? null : ConceptosEquivalentes.Canonico(cargo.Codigo);
                var nombre = codigo is not null && catalogo.TryGetValue(codigo, out var n) ? n : cargo.Nombre;
                columnas[cargo.Clave] = new ConceptoCuadro { Clave = cargo.Clave, Codigo = codigo, Nombre = nombre.ToUpperInvariant() };
            }

            filas.Add(new FilaCuadro
            {
                PadronId = contrato.PadronId,
                Tienda = contrato.Tienda,
                Reg = contrato.Reg,
                Nombre = contrato.Nombre,
                Piso = contrato.Piso,
                PisoOrden = contrato.PisoOrden,
                Dni = contrato.Dni,
                Ruc = contrato.Ruc,
                InquilinoId = contrato.InquilinoId,
                RepresentanteLegal = contrato.RepresentanteLegal,
                Situacion = contrato.Situacion,
                LecturaAnterior = contrato.LecturaAnterior,
                LecturaActual = contrato.LecturaActual,
                Consumo = contrato.Consumo,
                Calculo = fila,
            });
        }

        return new CuadroMantenimientoResultado
        {
            Mes = mes,
            Anno = anno,
            LecturaHasta = LaMasUsada(filas.Select(f => f.Calculo.LecturaHasta)),
            UltimoDiaPago = LaMasUsada(filas.Select(f => f.Calculo.UltimoDiaPago)),
            Conceptos = columnas.Values
                .OrderBy(c => c.Codigo is not null && Array.IndexOf(OrdenColumnas, c.Codigo) >= 0
                    ? Array.IndexOf(OrdenColumnas, c.Codigo)
                    : OrdenColumnas.Length)
                .ThenBy(c => c.Nombre, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            // FoxPro ordenaba por orden_p (piso físico) y tienda.
            Filas = filas
                .OrderBy(f => f.PisoOrden ?? int.MaxValue)
                .ThenBy(f => f.Tienda, StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f.Reg)
                .ToList(),
        };
    }

    private static DateTime? LaMasUsada(IEnumerable<DateTime?> fechas) =>
        fechas.Where(f => f is not null)
            .GroupBy(f => f!.Value.Date)
            .OrderByDescending(g => g.Count())
            .ThenByDescending(g => g.Key)
            .Select(g => (DateTime?)g.Key)
            .FirstOrDefault();
}
