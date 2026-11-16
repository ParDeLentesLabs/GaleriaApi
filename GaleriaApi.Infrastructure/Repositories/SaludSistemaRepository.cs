using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class SaludSistemaRepository : BaseRepository, ISaludSistemaRepository
{
    public SaludSistemaRepository(IConfiguration configuration) : base(configuration) { }

    public async Task<DiskMetricDto> ObtenerDiscoSqlServerAsync(CancellationToken ct = default)
    {
        try
        {
            await using var conn = CreateConnection();
            await conn.OpenAsync(ct);

            const string sql = @"
                SELECT
                    total_bytes     / 1073741824.0 AS TotalGB,
                    available_bytes / 1073741824.0 AS AvailableGB,
                    (total_bytes - available_bytes) / 1073741824.0 AS UsedGB,
                    (total_bytes - available_bytes) * 100.0 / total_bytes AS UsedPct
                FROM sys.dm_os_volume_stats(DB_ID(), 1)";

            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 10 };
            await using var reader = await cmd.ExecuteReaderAsync(ct);

            if (!await reader.ReadAsync(ct))
                return new DiskMetricDto { Disponible = false, MensajeError = "Sin datos de volumen SQL Server." };

            // Las divisiones con literal decimal devuelven numeric, no float: leer con Convert.
            double totalGB     = Convert.ToDouble(reader.GetValue(0));
            double availableGB = Convert.ToDouble(reader.GetValue(1));
            double usadoGB     = Convert.ToDouble(reader.GetValue(2));
            double usedPct     = Convert.ToDouble(reader.GetValue(3));

            return new DiskMetricDto
            {
                TotalGB       = Math.Round(totalGB,     2),
                UsadoGB       = Math.Round(usadoGB,     2),
                LibreGB       = Math.Round(availableGB, 2),
                PorcentajeUso = Math.Round(usedPct,     1),
                Estado        = GetEstado(usedPct),
            };
        }
        catch (Exception ex)
        {
            return new DiskMetricDto { Disponible = false, MensajeError = ex.Message };
        }
    }

    // ── Métricas SQL Server ────────────────────────────────────────────────────

    private const string SqlMemoria = @"
        SELECT
            CAST((SELECT value_in_use FROM sys.configurations WHERE name = 'max server memory (MB)') AS bigint) AS MaxServerMemoryMB,
            m.total_physical_memory_kb     / 1024.0 AS RamVistaMB,
            m.available_physical_memory_kb / 1024.0 AS RamDisponibleMB,
            ISNULL((SELECT TOP 1 cntr_value FROM sys.dm_os_performance_counters WHERE counter_name = 'Target Server Memory (KB)'), 0) / 1024.0 AS TargetMB,
            ISNULL((SELECT TOP 1 cntr_value FROM sys.dm_os_performance_counters WHERE counter_name = 'Total Server Memory (KB)'), 0)  / 1024.0 AS TotalMB,
            ISNULL((SELECT TOP 1 cntr_value FROM sys.dm_os_performance_counters WHERE counter_name = 'Database Cache Memory (KB)'), 0) / 1024.0 AS CacheDatosMB,
            ISNULL((SELECT TOP 1 cntr_value FROM sys.dm_os_performance_counters WHERE counter_name = 'Page life expectancy' AND object_name LIKE '%Buffer Manager%'), 0) AS PageLifeExpectancy,
            CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(50)) AS Version,
            (SELECT sqlserver_start_time FROM sys.dm_os_sys_info) AS InicioServicio,
            DB_NAME() AS BaseAplicacion
        FROM sys.dm_os_sys_memory m;";

    // Tamaño de datos/log de cada base ONLINE. El espacio usado real solo se puede leer desde
    // dentro de cada base (sys.dm_db_file_space_usage), por eso el cursor con USE dinámico.
    // COLLATE DATABASE_DEFAULT: sys.databases.name usa la collation del servidor y las variables
    // de tabla la de la base actual; sin esto el JOIN falla con conflicto de collation.
    private const string SqlBases = @"
        SET NOCOUNT ON;
        DECLARE @usado TABLE (BaseDatos sysname, UsadoMB float);
        DECLARE @log   TABLE (BaseDatos sysname, LogMB float, LogUsadoPct float, Estado int);
        BEGIN TRY INSERT INTO @log EXEC('DBCC SQLPERF(LOGSPACE) WITH NO_INFOMSGS'); END TRY BEGIN CATCH END CATCH;

        DECLARE @db sysname, @sql nvarchar(600);
        DECLARE c CURSOR LOCAL FAST_FORWARD FOR
            SELECT name FROM sys.databases
            WHERE state_desc = 'ONLINE' AND database_id > 4 AND HAS_DBACCESS(name) = 1;
        OPEN c; FETCH NEXT FROM c INTO @db;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            SET @sql = N'USE ' + QUOTENAME(@db) + N'; SELECT DB_NAME(), CAST(SUM(allocated_extent_page_count) * 8 / 1024.0 AS float) FROM sys.dm_db_file_space_usage;';
            BEGIN TRY INSERT INTO @usado EXEC sp_executesql @sql; END TRY BEGIN CATCH END CATCH;
            FETCH NEXT FROM c INTO @db;
        END
        CLOSE c; DEALLOCATE c;

        DECLARE @res TABLE (Nombre sysname, Recovery nvarchar(60), DatosMB float, LogMB float,
                            DatosUsadosMB float NULL, LogUsadoPct float NULL, EsAplicacion int);

        INSERT INTO @res
        SELECT d.name,
               d.recovery_model_desc,
               CAST(SUM(CASE WHEN f.type_desc = 'ROWS' THEN f.size ELSE 0 END) * 8 / 1024.0 AS float),
               CAST(SUM(CASE WHEN f.type_desc = 'LOG'  THEN f.size ELSE 0 END) * 8 / 1024.0 AS float),
               u.UsadoMB,
               l.LogUsadoPct,
               CASE WHEN d.name COLLATE DATABASE_DEFAULT = DB_NAME() THEN 1 ELSE 0 END
        FROM sys.databases d
        JOIN sys.master_files f ON f.database_id = d.database_id
        LEFT JOIN @usado u ON u.BaseDatos = d.name COLLATE DATABASE_DEFAULT
        LEFT JOIN @log   l ON l.BaseDatos = d.name COLLATE DATABASE_DEFAULT
        WHERE d.state_desc = 'ONLINE'
        GROUP BY d.name, d.recovery_model_desc, u.UsadoMB, l.LogUsadoPct;

        -- Un login de mínimo privilegio (producción: db_owner de su base + VIEW SERVER STATE) no ve
        -- sys.master_files: sin VIEW ANY DEFINITION la consulta de arriba vuelve vacía. Su propia base
        -- siempre se puede medir con sys.database_files.
        IF NOT EXISTS (SELECT 1 FROM @res WHERE EsAplicacion = 1)
            INSERT INTO @res
            SELECT DB_NAME(),
                   (SELECT recovery_model_desc FROM sys.databases WHERE database_id = DB_ID()),
                   CAST(SUM(CASE WHEN f.type_desc = 'ROWS' THEN f.size ELSE 0 END) * 8 / 1024.0 AS float),
                   CAST(SUM(CASE WHEN f.type_desc = 'LOG'  THEN f.size ELSE 0 END) * 8 / 1024.0 AS float),
                   (SELECT TOP 1 UsadoMB FROM @usado WHERE BaseDatos = DB_NAME()),
                   (SELECT TOP 1 LogUsadoPct FROM @log WHERE BaseDatos = DB_NAME()),
                   1
            FROM sys.database_files f;

        SELECT Nombre, Recovery, DatosMB, LogMB, DatosUsadosMB, LogUsadoPct, EsAplicacion
        FROM @res
        ORDER BY EsAplicacion DESC, DatosMB DESC;";

    private const string SqlTablas = @"
        SELECT TOP 10
               s.name + '.' + t.name AS Nombre,
               SUM(CASE WHEN i.index_id IN (0, 1) THEN p.rows ELSE 0 END) AS Filas,
               CAST(SUM(a.total_pages) * 8 / 1024.0 AS float) AS TotalMB
        FROM sys.tables t
        JOIN sys.schemas s          ON s.schema_id = t.schema_id
        JOIN sys.indexes i          ON t.object_id = i.object_id
        JOIN sys.partitions p       ON i.object_id = p.object_id AND i.index_id = p.index_id
        JOIN sys.allocation_units a ON p.partition_id = a.container_id
        GROUP BY s.name, t.name
        ORDER BY TotalMB DESC;";

    // Una fila por base de la aplicación y por día UTC. Crea la tabla si falta (migración 018).
    private const string SqlSnapshot = @"
        SET NOCOUNT ON;
        IF OBJECT_ID('dbo.SistemaMetricaBaseDatos', 'U') IS NULL
        BEGIN
            CREATE TABLE dbo.SistemaMetricaBaseDatos (
                Id            int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SistemaMetricaBaseDatos PRIMARY KEY,
                FechaUtc      datetime2(0) NOT NULL CONSTRAINT DF_SistemaMetricaBaseDatos_FechaUtc DEFAULT SYSUTCDATETIME(),
                BaseDatos     nvarchar(128) NOT NULL,
                DatosMB       float NOT NULL,
                DatosUsadosMB float NULL,
                LogMB         float NOT NULL,
                LogUsadoPct   float NULL
            );
            CREATE INDEX IX_SistemaMetricaBaseDatos_Base_Fecha ON dbo.SistemaMetricaBaseDatos (BaseDatos, FechaUtc);
        END;

        IF NOT EXISTS (SELECT 1 FROM dbo.SistemaMetricaBaseDatos
                       WHERE BaseDatos = DB_NAME() AND CAST(FechaUtc AS date) = CAST(SYSUTCDATETIME() AS date))
        BEGIN
            DECLARE @log TABLE (BaseDatos sysname, LogMB float, LogUsadoPct float, Estado int);
            BEGIN TRY INSERT INTO @log EXEC('DBCC SQLPERF(LOGSPACE) WITH NO_INFOMSGS'); END TRY BEGIN CATCH END CATCH;

            INSERT INTO dbo.SistemaMetricaBaseDatos (BaseDatos, DatosMB, DatosUsadosMB, LogMB, LogUsadoPct)
            SELECT DB_NAME(),
                   (SELECT CAST(SUM(size) * 8 / 1024.0 AS float) FROM sys.database_files WHERE type_desc = 'ROWS'),
                   (SELECT CAST(SUM(allocated_extent_page_count) * 8 / 1024.0 AS float) FROM sys.dm_db_file_space_usage),
                   (SELECT CAST(SUM(size) * 8 / 1024.0 AS float) FROM sys.database_files WHERE type_desc = 'LOG'),
                   (SELECT TOP 1 LogUsadoPct FROM @log WHERE BaseDatos = DB_NAME() COLLATE DATABASE_DEFAULT);
            SELECT 1;
        END
        ELSE SELECT 0;";

    private const string SqlCrecimiento = @"
        SELECT FechaUtc, BaseDatos, DatosMB, DatosUsadosMB, LogMB
        FROM dbo.SistemaMetricaBaseDatos
        WHERE FechaUtc >= DATEADD(day, -@Dias, SYSUTCDATETIME())
        ORDER BY FechaUtc;";

    public async Task<SqlServerMetricasDto> ObtenerMetricasSqlServerAsync(CancellationToken ct = default)
    {
        SqlConnection conn;
        try
        {
            conn = CreateConnection();
            await conn.OpenAsync(ct);
        }
        catch (Exception ex)
        {
            return new SqlServerMetricasDto
            {
                Disponible   = false,
                MensajeError = ex.Message,
                Memoria      = new SqlMemoriaDto { Disponible = false, MensajeError = ex.Message },
            };
        }

        await using (conn)
        {
            var errores = new List<string>();

            // 1) Memoria + versión (si esto falla, no hay permiso VIEW SERVER STATE: nada más va a funcionar)
            SqlMemoriaDto memoria;
            string? version = null;
            DateTime? inicio = null;
            string baseApp = "";
            try
            {
                await using var cmd = new SqlCommand(SqlMemoria, conn) { CommandTimeout = 15 };
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct))
                    return new SqlServerMetricasDto { Disponible = false, MensajeError = "Sin datos de memoria de SQL Server." };

                long maxMem = r.IsDBNull(0) ? long.MaxValue : Convert.ToInt64(r.GetValue(0));
                memoria = new SqlMemoriaDto
                {
                    MaxServerMemoryMB     = maxMem >= 2147483647 ? null : maxMem,
                    RamVistaMB            = Math.Round(Convert.ToDouble(r.GetValue(1)), 0),
                    RamDisponibleMB       = Math.Round(Convert.ToDouble(r.GetValue(2)), 0),
                    TargetMB              = Math.Round(Convert.ToDouble(r.GetValue(3)), 0),
                    TotalMB               = Math.Round(Convert.ToDouble(r.GetValue(4)), 0),
                    CacheDatosMB          = Math.Round(Convert.ToDouble(r.GetValue(5)), 0),
                    PageLifeExpectancySeg = Convert.ToInt64(r.GetValue(6)),
                };
                version = r.IsDBNull(7) ? null : r.GetString(7);
                inicio  = r.IsDBNull(8) ? null : r.GetDateTime(8);
                baseApp = r.IsDBNull(9) ? "" : r.GetString(9);
            }
            catch (Exception ex)
            {
                return new SqlServerMetricasDto
                {
                    Disponible   = false,
                    MensajeError = ex.Message,
                    Memoria      = new SqlMemoriaDto { Disponible = false, MensajeError = ex.Message },
                };
            }

            // 2) Bases de datos (independiente: si falla, el resto sigue disponible)
            var bases = new List<BaseDatosMetricaDto>();
            try
            {
                await using var cmd = new SqlCommand(SqlBases, conn) { CommandTimeout = 30 };
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                {
                    bases.Add(new BaseDatosMetricaDto
                    {
                        Nombre        = r.GetString(0),
                        Recovery      = r.GetString(1),
                        DatosMB       = Math.Round(Convert.ToDouble(r.GetValue(2)), 1),
                        LogMB         = Math.Round(Convert.ToDouble(r.GetValue(3)), 1),
                        DatosUsadosMB = r.IsDBNull(4) ? null : Math.Round(Convert.ToDouble(r.GetValue(4)), 1),
                        LogUsadoPct   = r.IsDBNull(5) ? null : Math.Round(Convert.ToDouble(r.GetValue(5)), 1),
                        EsAplicacion  = Convert.ToInt32(r.GetValue(6)) == 1,
                    });
                }
            }
            catch (Exception ex)
            {
                errores.Add("Bases de datos: " + ex.Message);
            }

            // 3) Tablas más grandes de la base de la aplicación
            var tablas = new List<TablaMetricaDto>();
            try
            {
                await using var cmd = new SqlCommand(SqlTablas, conn) { CommandTimeout = 30 };
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                {
                    tablas.Add(new TablaMetricaDto
                    {
                        Nombre  = r.GetString(0),
                        Filas   = Convert.ToInt64(r.GetValue(1)),
                        TotalMB = Math.Round(Convert.ToDouble(r.GetValue(2)), 2),
                    });
                }
            }
            catch (Exception ex)
            {
                errores.Add("Tablas: " + ex.Message);
            }

            return new SqlServerMetricasDto
            {
                Disponible       = true,
                MensajeError     = errores.Count > 0 ? string.Join(" | ", errores) : null,
                Version          = version,
                InicioServicio   = inicio,
                BaseAplicacion   = baseApp,
                Memoria          = memoria,
                BasesDatos       = bases,
                TablasMasGrandes = tablas,
            };
        }
    }

    public async Task<bool> RegistrarSnapshotCrecimientoAsync(CancellationToken ct = default)
    {
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(SqlSnapshot, conn) { CommandTimeout = 30 };
        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result) == 1;
    }

    public async Task<IReadOnlyList<CrecimientoPuntoDto>> ObtenerCrecimientoAsync(int dias, CancellationToken ct = default)
    {
        var puntos = new List<CrecimientoPuntoDto>();
        try
        {
            await using var conn = CreateConnection();
            await conn.OpenAsync(ct);
            await using var cmd = new SqlCommand(SqlCrecimiento, conn) { CommandTimeout = 15 };
            cmd.Parameters.AddWithValue("@Dias", dias);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                puntos.Add(new CrecimientoPuntoDto
                {
                    FechaUtc      = r.GetDateTime(0),
                    BaseDatos     = r.GetString(1),
                    DatosMB       = Math.Round(Convert.ToDouble(r.GetValue(2)), 1),
                    DatosUsadosMB = r.IsDBNull(3) ? null : Math.Round(Convert.ToDouble(r.GetValue(3)), 1),
                    LogMB         = Math.Round(Convert.ToDouble(r.GetValue(4)), 1),
                });
            }
        }
        catch
        {
            // Tabla inexistente (migración 018 no ejecutada y sin permiso de crearla) → sin historial.
        }
        return puntos;
    }

    private static string GetEstado(double pct) =>
        pct >= 95 ? "critico" : pct >= 85 ? "advertencia" : "ok";

    /// <summary>
    /// Revisa los catalogos que la galeria necesita para operar. Varias pantallas quedan
    /// inutilizables si estan vacios (tipos de documento de gastos, tipo de cambio,
    /// plantilla de contrato), y antes eso solo se descubria al chocar con la pantalla.
    /// </summary>
    public async Task<IReadOnlyList<RevisionConfiguracionDto>> ObtenerRevisionConfiguracionAsync(
        int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT
                (SELECT COUNT(1) FROM dbo.Comprobante WHERE EmpresaId = @EmpresaId)          AS TiposDocumento,
                (SELECT COUNT(1) FROM dbo.Movimiento
                  WHERE EmpresaId = @EmpresaId AND UPPER(ISNULL(Op,'')) IN ('E','EC')
                    AND Documento IS NOT NULL AND LTRIM(RTRIM(Documento)) <> '')             AS DocumentosUsados,
                (SELECT MAX(Fecha) FROM dbo.TipoCambioSunat)                                 AS UltimoTipoCambio,
                (SELECT COUNT(1) FROM dbo.PlantillaContrato WHERE EmpresaId = @EmpresaId)    AS Plantillas,
                (SELECT COUNT(1) FROM dbo.ConceptoEgreso WHERE EmpresaId = @EmpresaId)      AS ConceptosEgreso,
                (SELECT TOP 1 PorcentajeIGV FROM dbo.ConstantesImpuesto WHERE EmpresaId = @EmpresaId) AS IgvImpuestos,
                (SELECT TOP 1 LTRIM(RTRIM(ISNULL(RazonSocial,''))) FROM dbo.Empresa WHERE EmpresaId = @EmpresaId) AS RazonSocial,
                (SELECT TOP 1 LTRIM(RTRIM(ISNULL(Ruc,'')))         FROM dbo.Empresa WHERE EmpresaId = @EmpresaId) AS RucEmpresa;
            """;

        var items = new List<RevisionConfiguracionDto>();
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return items;

        int tipos      = r.IsDBNull(0) ? 0 : r.GetInt32(0);
        int usados     = r.IsDBNull(1) ? 0 : r.GetInt32(1);
        DateTime? tc   = r.IsDBNull(2) ? null : r.GetDateTime(2);
        int plantillas = r.IsDBNull(3) ? 0 : r.GetInt32(3);
        int conceptos  = r.IsDBNull(4) ? 0 : r.GetInt32(4);
        decimal? igv   = r.IsDBNull(5) ? null : r.GetDecimal(5);
        string razon   = r.IsDBNull(6) ? "" : r.GetString(6);
        string ruc     = r.IsDBNull(7) ? "" : r.GetString(7);

        items.Add(new RevisionConfiguracionDto
        {
            Nombre  = "Tipos de documento de gastos",
            Estado  = (tipos + usados) > 0 ? "ok" : "aviso",
            Detalle = (tipos + usados) > 0
                ? $"{tipos + usados} tipo(s) disponibles."
                : "No hay ninguno. Al registrar el primer gasto se puede escribir el tipo (FACTURA, BOLETA...).",
            Ruta    = "/comprobantes/gastos",
        });

        var diasTc = tc.HasValue ? (DateTime.Today - tc.Value.Date).TotalDays : (double?)null;
        items.Add(new RevisionConfiguracionDto
        {
            Nombre  = "Tipo de cambio SUNAT",
            Estado  = diasTc is null || diasTc > 7 ? "aviso" : "ok",
            Detalle = tc.HasValue
                ? $"Último registrado: {tc:dd/MM/yyyy} ({(int)diasTc!} día(s))."
                : "No hay ningún tipo de cambio registrado; los cobros en dólares no se pueden convertir.",
            Ruta    = "/mantenimiento/tipo-cambio",
        });

        items.Add(new RevisionConfiguracionDto
        {
            Nombre  = "Plantilla de contrato",
            Estado  = plantillas > 0 ? "ok" : "aviso",
            Detalle = plantillas > 0
                ? "Plantilla propia guardada."
                : "Se usa la plantilla por defecto del sistema; puede personalizarse.",
            Ruta    = "/mantenimiento/plantilla-contrato",
        });

        items.Add(new RevisionConfiguracionDto
        {
            Nombre  = "Conceptos de egreso",
            Estado  = conceptos > 0 ? "ok" : "aviso",
            Detalle = conceptos > 0 ? $"{conceptos} concepto(s) configurados."
                                    : "Sin conceptos: los egresos de caja no tendrán a qué imputarse.",
            Ruta    = "/mantenimiento/plan-cuentas",
        });

        // Persona natural (RUC que empieza en 10) no factura con IGV: el 18% inflaría el
        // impuesto de arrendamiento.
        var esPersonaNatural = ruc.StartsWith("10", StringComparison.Ordinal);
        items.Add(new RevisionConfiguracionDto
        {
            Nombre  = "IGV para el cálculo de arrendamiento",
            Estado  = esPersonaNatural && igv.GetValueOrDefault() > 0 ? "aviso" : "ok",
            Detalle = igv.HasValue
                ? (esPersonaNatural && igv.Value > 0
                    ? $"Está en {igv.Value:0.##}% y el RUC {ruc} es de persona natural: normalmente corresponde 0%."
                    : $"Configurado en {igv.Value:0.##}%.")
                : "No hay constantes de impuestos configuradas.",
            Ruta    = "/impuestos/constantes",
        });

        items.Add(new RevisionConfiguracionDto
        {
            Nombre  = "Datos de la empresa",
            Estado  = string.IsNullOrWhiteSpace(razon) || string.IsNullOrWhiteSpace(ruc) ? "aviso" : "ok",
            Detalle = string.IsNullOrWhiteSpace(razon) || string.IsNullOrWhiteSpace(ruc)
                ? "Falta la razón social o el RUC; el contrato saldría con el arrendador incompleto."
                : $"{razon} — RUC {ruc}.",
            Ruta    = "/mantenimiento/configuracion-galeria",
        });

        return items;
    }
}
