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

    public async Task<int> ObtenerProximoReciboCtaCteAsync(int empresaId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT ISNULL(MAX(TRY_CAST(Recibo AS INT)), 0) + 1
            FROM dbo.CtaCte WITH (NOLOCK)
            WHERE EmpresaId = @EmpresaId AND ISNUMERIC(Recibo) = 1;
            """;
        await using var conn = CreateConnection();
        await conn.OpenAsync(cancellationToken);
        await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 10 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken));
    }

    public async Task<int> GenerarCtaCteAsync(
        int empresaId, IReadOnlyList<CtaCteLinea> lineas, CancellationToken cancellationToken = default)
    {
        const string checkSql = """
            SELECT COUNT(1) FROM dbo.CtaCte
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(Puesto))    = @Puesto
              AND LTRIM(RTRIM(Mes))       = @Mes
              AND Anno                    = @Anno
              AND LTRIM(RTRIM(CConcepto)) = @CConcepto
              AND UPPER(LTRIM(RTRIM(ISNULL(Concepto,'')))) <> 'ANULADO';
            """;

        const string insertSql = """
            INSERT INTO dbo.CtaCte
                (EmpresaId, Puesto, Fecha, Recibo, Concepto, CConcepto,
                 Mes, Anno, Moneda, MontoD, FechaVen, Grupo,
                 Reg, Piso, Obs, FechaCreacion)
            VALUES
                (@EmpresaId, @Puesto, @Fecha, @Recibo, @Concepto, @CConcepto,
                 @Mes, @Anno, @Moneda, @Monto, @FechaVen, @Grupo,
                 @Reg, @Piso, @Obs, GETDATE());
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(cancellationToken);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(cancellationToken);

        int inserted = 0;
        try
        {
            foreach (var l in lineas)
            {
                await using var checkCmd = new SqlCommand(checkSql, conn, tx);
                checkCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                checkCmd.Parameters.AddWithValue("@Puesto",    l.Puesto);
                checkCmd.Parameters.AddWithValue("@Mes",       l.Mes.ToString());
                checkCmd.Parameters.AddWithValue("@Anno",      l.Anno);
                checkCmd.Parameters.AddWithValue("@CConcepto", l.CConcepto);
                var count = Convert.ToInt32(await checkCmd.ExecuteScalarAsync(cancellationToken));
                if (count > 0) continue;

                await using var insertCmd = new SqlCommand(insertSql, conn, tx);
                insertCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                insertCmd.Parameters.AddWithValue("@Puesto",    l.Puesto);
                insertCmd.Parameters.AddWithValue("@Fecha",     l.FechaEmision.Date);
                insertCmd.Parameters.AddWithValue("@Recibo",    l.Recibo);
                insertCmd.Parameters.AddWithValue("@Concepto",  l.Concepto);
                insertCmd.Parameters.AddWithValue("@CConcepto", l.CConcepto);
                insertCmd.Parameters.AddWithValue("@Mes",       l.Mes.ToString());
                insertCmd.Parameters.AddWithValue("@Anno",      l.Anno);
                insertCmd.Parameters.AddWithValue("@Moneda",    l.Moneda);
                insertCmd.Parameters.AddWithValue("@Monto",     l.Monto);
                insertCmd.Parameters.AddWithValue("@FechaVen",  l.FechaVencimiento.Date);
                insertCmd.Parameters.AddWithValue("@Grupo",     l.Grupo);
                insertCmd.Parameters.AddWithValue("@Reg",       l.Reg);
                insertCmd.Parameters.AddWithValue("@Piso",      RecortarPiso(l.Piso, 20));
                insertCmd.Parameters.AddWithValue("@Obs",       (object?)l.Obs  ?? DBNull.Value);
                await insertCmd.ExecuteNonQueryAsync(cancellationToken);
                inserted++;
            }
            await tx.CommitAsync(cancellationToken);
            return inserted;
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<(int Insertadas, int Omitidas, int FueraDeContrato)> GenerarLoteAsync(
        int empresaId, IReadOnlyList<DeudaLinea> lineas, CancellationToken cancellationToken = default)
    {
        // Se lee tambien el Reg y el periodo del contrato: sin Reg la cuota no aparece en
        // Cobranzas (filtra por contrato) y sin el periodo se podian generar cuotas de meses
        // posteriores al fin del contrato, que descuadraban el total impreso en el recibo.
        // Tras una renovacion la tienda tiene varios contratos: manda el vigente.
        const string padronSql = """
            SELECT TOP 1 DNI, RUC, Nombre, Reg, FechaInicio, FechaFin
            FROM dbo.PadronActivo
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(Puesto)) = @Tienda
              AND ISNULL(Activo,'') <> 'N'
            ORDER BY FechaFin DESC, PadronId DESC;
            -- Se ordena por FechaFin y no por EstadoContrato: dbo.PadronActivo es una vista
            -- SELECT * creada antes de que existiera esa columna, asi que no la expone.
            """;

        // Evita generar dos veces la cuota del mismo mes para la misma tienda: se ignoran las
        // cuotas anuladas para poder regenerar una que se dio de baja.
        const string duplicadaSql = """
            SELECT COUNT(1)
            FROM dbo.Movimiento
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(Codigo)) = @Codigo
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

        // Resuelve los datos de Padrón una sola vez por puesto único.
        // Evita N consultas repetidas para el mismo puesto dentro del mismo lote.
        var uniquePuestos = lineas
            .Select(l => l.Tienda)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var padronMap = new Dictionary<string, (string? Dni, string? Ruc, string? Afiliado, int? Reg, DateTime? Inicio, DateTime? Fin)>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var puesto in uniquePuestos)
        {
            await using var padronCmd = new SqlCommand(padronSql, connection);
            padronCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            padronCmd.Parameters.AddWithValue("@Tienda", puesto);

            await using var pr = await padronCmd.ExecuteReaderAsync(cancellationToken);
            padronMap[puesto] = await pr.ReadAsync(cancellationToken)
                ? (
                    pr.IsDBNull(0) ? null : pr.GetString(0),
                    pr.IsDBNull(1) ? null : pr.GetString(1),
                    pr.IsDBNull(2) ? null : pr.GetString(2),
                    pr.IsDBNull(3) ? (int?)null : pr.GetInt32(3),
                    pr.IsDBNull(4) ? (DateTime?)null : pr.GetDateTime(4),
                    pr.IsDBNull(5) ? (DateTime?)null : pr.GetDateTime(5)
                  )
                : (null, null, null, null, null, null);
        }

        const string markPendienteSql = """
            UPDATE dbo.Padron
            SET CancelaAlquiler = 'PENDIENTE'
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(Puesto)) = @Tienda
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
            foreach (var linea in lineas)
            {
                var (dni, ruc, afiliado, regPadron, inicio, fin) = padronMap.TryGetValue(linea.Tienda, out var pd)
                    ? pd
                    : (null, null, null, null, null, null);
                var reg = linea.Reg ?? regPadron;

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
                inserted += await command.ExecuteNonQueryAsync(cancellationToken);
            }

            // After inserting debts, mark each affected tienda as PENDIENTE in Padron
            // (only if it wasn't already PENDIENTE — don't overwrite an active pending state)
            foreach (var puesto in uniquePuestos)
            {
                await using var markCmd = new SqlCommand(markPendienteSql, connection, tx);
                markCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                markCmd.Parameters.AddWithValue("@Tienda", puesto);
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

    public async Task<IReadOnlyList<CtaCteFila>> BuscarCtaCteRangoAsync(
        int empresaId, string reciboDesde, string reciboHasta, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT CtaCteId, Recibo, Puesto, Nombre, Reg, Piso, Grupo, CConcepto, Mes, Anno, MontoD, Moneda, Concepto
            FROM dbo.CtaCte
            WHERE EmpresaId = @EmpresaId
              AND TRY_CAST(Recibo AS INT) IS NOT NULL
              AND TRY_CAST(Recibo AS INT) >= TRY_CAST(@RecDesde AS INT)
              AND TRY_CAST(Recibo AS INT) <= TRY_CAST(@RecHasta AS INT)
            ORDER BY TRY_CAST(Recibo AS INT), Puesto;
            """;

        var list = new List<CtaCteFila>();
        await using var conn = CreateConnection();
        await conn.OpenAsync(cancellationToken);
        await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 30 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@RecDesde",  reciboDesde);
        cmd.Parameters.AddWithValue("@RecHasta",  reciboHasta);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(new CtaCteFila
            {
                Id        = r.GetInt32(0),
                Recibo    = r.GetString(1),
                Puesto    = r.GetString(2),
                Nombre    = r.IsDBNull(3)  ? null : r.GetString(3),
                Reg       = r.IsDBNull(4)  ? null : r.GetInt32(4),
                Piso      = r.IsDBNull(5)  ? null : r.GetString(5),
                Grupo     = r.IsDBNull(6)  ? null : r.GetString(6),
                CConcepto = r.IsDBNull(7)  ? null : r.GetString(7),
                Mes       = r.IsDBNull(8)  ? null : r.GetString(8),
                Anno      = r.IsDBNull(9)  ? null : r.GetInt32(9),
                MontoD    = r.IsDBNull(10) ? 0m   : r.GetDecimal(10),
                Moneda    = r.IsDBNull(11) ? null : r.GetString(11),
                Concepto  = r.IsDBNull(12) ? null : r.GetString(12),
            });
        }
        return list;
    }

    public async Task<int> EliminarCtaCteAsync(
        int empresaId, IReadOnlyList<int> ids, CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0) return 0;

        var paramNames = ids.Select((_, i) => $"@Id{i}").ToArray();
        var sql = $"""
            DELETE FROM dbo.CtaCte
            WHERE EmpresaId = @EmpresaId
              AND CtaCteId IN ({string.Join(',', paramNames)});
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(cancellationToken);
        await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 30 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        for (int i = 0; i < ids.Count; i++)
            cmd.Parameters.AddWithValue(paramNames[i], ids[i]);

        return await cmd.ExecuteNonQueryAsync(cancellationToken);
    }
}
