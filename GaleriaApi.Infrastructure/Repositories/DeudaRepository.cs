using GaleriaApi.Domain.Entities;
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
            WHERE EmpresaId = @EmpresaId AND TRY_CAST(Recibo AS INT) IS NOT NULL;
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

        const string updateSaldoSql = """
            UPDATE dbo.SituacionActual
            SET SaldoSoles = ISNULL(SaldoSoles, 0) + @Monto
            WHERE SituacionActualId = COALESCE(
                (SELECT TOP(1) SituacionActualId FROM dbo.SituacionActual
                 WHERE EmpresaId = @EmpresaId AND LTRIM(RTRIM(Tienda)) = @Puesto AND Reg = @Reg),
                (SELECT TOP(1) SituacionActualId FROM dbo.SituacionActual
                 WHERE EmpresaId = @EmpresaId AND LTRIM(RTRIM(Tienda)) = @Puesto
                 ORDER BY Reg));
            """;

        const string nextReciboSql = """
            SELECT ISNULL(MAX(TRY_CAST(Recibo AS INT)), 0) + 1
            FROM dbo.CtaCte WITH (UPDLOCK, HOLDLOCK)
            WHERE EmpresaId = @EmpresaId AND TRY_CAST(Recibo AS INT) IS NOT NULL;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(cancellationToken);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(cancellationToken);

        int inserted = 0;
        try
        {
            // Calcula el proximo recibo dentro de la transaccion con UPDLOCK para evitar
            // colisiones cuando dos usuarios generan deuda al mismo tiempo.
            await using var nextCmd = new SqlCommand(nextReciboSql, conn, tx) { CommandTimeout = 10 };
            nextCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            int nextRecibo = Convert.ToInt32(await nextCmd.ExecuteScalarAsync(cancellationToken));
            int reciboOffset = 0;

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

                var recibo = (nextRecibo + reciboOffset).ToString().PadLeft(8, '0');
                reciboOffset++;

                await using var insertCmd = new SqlCommand(insertSql, conn, tx);
                insertCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                insertCmd.Parameters.AddWithValue("@Puesto",    l.Puesto);
                insertCmd.Parameters.AddWithValue("@Fecha",     l.FechaEmision.Date);
                insertCmd.Parameters.AddWithValue("@Recibo",    recibo);
                insertCmd.Parameters.AddWithValue("@Concepto",  l.Concepto);
                insertCmd.Parameters.AddWithValue("@CConcepto", l.CConcepto);
                insertCmd.Parameters.AddWithValue("@Mes",       l.Mes.ToString());
                insertCmd.Parameters.AddWithValue("@Anno",      l.Anno);
                insertCmd.Parameters.AddWithValue("@Moneda",    l.Moneda);
                insertCmd.Parameters.AddWithValue("@Monto",     l.Monto);
                insertCmd.Parameters.AddWithValue("@FechaVen",  l.FechaVencimiento.Date);
                insertCmd.Parameters.AddWithValue("@Grupo",     l.Grupo);
                insertCmd.Parameters.AddWithValue("@Reg",       l.Reg);
                insertCmd.Parameters.AddWithValue("@Piso",      (object?)l.Piso ?? DBNull.Value);
                insertCmd.Parameters.AddWithValue("@Obs",       (object?)l.Obs  ?? DBNull.Value);
                await insertCmd.ExecuteNonQueryAsync(cancellationToken);

                // Reflejar la deuda en SituacionActual para que aparezca en Cobranza
                await using var saldoCmd = new SqlCommand(updateSaldoSql, conn, tx);
                saldoCmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                saldoCmd.Parameters.AddWithValue("@Puesto",    l.Puesto);
                saldoCmd.Parameters.AddWithValue("@Reg",       l.Reg);
                saldoCmd.Parameters.AddWithValue("@Monto",     l.Monto);
                await saldoCmd.ExecuteNonQueryAsync(cancellationToken);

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

    public async Task<int> GenerarLoteAsync(int empresaId, IReadOnlyList<DeudaLinea> lineas, CancellationToken cancellationToken = default)
    {
        const string padronSql = """
            SELECT TOP 1 DNI, RUC, Nombre
            FROM dbo.Padron
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(Puesto)) = @Tienda
              AND ISNULL(Activo,'') <> 'N';
            """;

        const string checkAlquilerSql = """
            SELECT COUNT(1) FROM dbo.Movimiento
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(Codigo)) = @Codigo
              AND Mes                  = @Mes
              AND Anno                 = @Anno
              AND LTRIM(RTRIM(Grupo))  = 'ALQUILER'
              AND Estado               = 0;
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

        var padronMap = new Dictionary<string, (string? Dni, string? Ruc, string? Afiliado)>(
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
                    pr.IsDBNull(2) ? null : pr.GetString(2)
                  )
                : (null, null, null);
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
            foreach (var linea in lineas)
            {
                // Skip si ya existe una deuda ALQUILER pendiente para este puesto/mes/año.
                // Previene duplicados si el usuario pulsa "Generar" dos veces.
                await using var checkCmd = new SqlCommand(checkAlquilerSql, connection, tx);
                checkCmd.Parameters.AddWithValue("@EmpresaId", linea.EmpresaId);
                checkCmd.Parameters.AddWithValue("@Codigo",    linea.Tienda);
                checkCmd.Parameters.AddWithValue("@Mes",       linea.Mes);
                checkCmd.Parameters.AddWithValue("@Anno",      linea.Anno);
                var existing = Convert.ToInt32(await checkCmd.ExecuteScalarAsync(cancellationToken));
                if (existing > 0) continue;

                var (dni, ruc, afiliado) = padronMap.TryGetValue(linea.Tienda, out var pd)
                    ? pd
                    : (null, null, null);

                bool esDolares = linea.Moneda.Equals("DOLARES", StringComparison.OrdinalIgnoreCase);

                await using var command = new SqlCommand(insertSql, connection, tx);
                command.Parameters.AddWithValue("@EmpresaId", linea.EmpresaId);
                command.Parameters.AddWithValue("@Codigo", linea.Tienda);
                command.Parameters.AddWithValue("@Reg", (object?)linea.Reg ?? DBNull.Value);
                command.Parameters.AddWithValue("@Piso", (object?)linea.Piso ?? DBNull.Value);
                command.Parameters.AddWithValue("@FechaVencimiento", linea.FechaVencimiento);
                command.Parameters.AddWithValue("@FInicio", linea.Desde);
                command.Parameters.AddWithValue("@FFinal", linea.Hasta);
                command.Parameters.AddWithValue("@MontoS", esDolares ? DBNull.Value : (object)linea.Importe);
                command.Parameters.AddWithValue("@MontoD", esDolares ? (object)linea.Importe : DBNull.Value);
                command.Parameters.AddWithValue("@Moneda", linea.Moneda);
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
            return inserted;
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<IReadOnlyList<CtaCteFila>> BuscarCtaCteRangoAsync(
        int empresaId, string reciboDesde, string reciboHasta, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT CtaCteId, Recibo, Puesto, Nombre, Reg, Piso, Grupo, CConcepto, Mes, Anno, MontoD, Moneda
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
