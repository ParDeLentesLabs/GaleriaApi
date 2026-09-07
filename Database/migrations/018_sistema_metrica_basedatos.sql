-- =====================================================================
-- 018_sistema_metrica_basedatos.sql
-- Historial diario de tamaño de la base de datos para el panel
-- "Estado del Sistema" (Mantenimiento → Estado del Sistema → SQL Server).
--
-- La API crea esta tabla sola si no existe (SaludSistemaRepository), este
-- script está para dejar constancia y para entornos donde el login de la
-- API no tenga permiso de CREATE TABLE.
-- Idempotente: se puede ejecutar varias veces.
-- =====================================================================

IF OBJECT_ID('dbo.SistemaMetricaBaseDatos', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.SistemaMetricaBaseDatos (
        Id            int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SistemaMetricaBaseDatos PRIMARY KEY,
        FechaUtc      datetime2(0) NOT NULL CONSTRAINT DF_SistemaMetricaBaseDatos_FechaUtc DEFAULT SYSUTCDATETIME(),
        BaseDatos     nvarchar(128) NOT NULL,
        DatosMB       float NOT NULL,   -- tamaño reservado de archivos de datos
        DatosUsadosMB float NULL,       -- páginas realmente ocupadas
        LogMB         float NOT NULL,   -- tamaño del archivo de log
        LogUsadoPct   float NULL        -- % del log en uso (DBCC SQLPERF(LOGSPACE))
    );
    CREATE INDEX IX_SistemaMetricaBaseDatos_Base_Fecha
        ON dbo.SistemaMetricaBaseDatos (BaseDatos, FechaUtc);
    PRINT 'Tabla dbo.SistemaMetricaBaseDatos creada.';
END
ELSE
    PRINT 'Tabla dbo.SistemaMetricaBaseDatos ya existe.';
GO

-- Permiso necesario para las métricas de memoria (sys.dm_os_*) si la API
-- NO se conecta con sa. Sustituir <login_api> por el login real:
-- GRANT VIEW SERVER STATE TO [<login_api>];
