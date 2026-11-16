/*
    021 — Arbitrios: factor por m² e históricos de generación
    ------------------------------------------------------------------
    dbo.ArbitrioFactor
        Una fila por cada vez que alguien cambia el factor (soles por m²). Nunca se
        actualiza ni se borra: el vigente es el último registrado.

    dbo.ArbitrioGeneracion
        Una fila por cada vez que se generan arbitrios de un período: factor usado,
        totales y quién lo hizo.

    dbo.ArbitrioGeneracionDetalle
        La foto de TODAS las tiendas del catálogo en esa generación, tengan o no
        contrato: metraje, factor, importe calculado, importe final y qué pasó
        (GENERADA, YA_GENERADA, SIN_CONTRATO, SIN_MONTO).

    Diseño pensado para crecer
        - Solo se inserta (append-only): nada se actualiza, así que se puede copiar a
          otro almacén sin reconciliar cambios.
        - El detalle va desnormalizado (repite empresa, período, código, cliente…): se
          lee sin cruces y se exporta tal cual.
        - Está agrupado físicamente por empresa y período, y comprimido por página.

    Volumen esperado: ~250 tiendas × 12 meses ≈ 3,000 filas al año por galería. SQL
    Server lo maneja sin esfuerzo durante años. Si más adelante hace falta análisis
    masivo entre muchas galerías, el camino es:
        1. índice columnstore agrupado sobre el detalle (compresión ~10x, agregaciones
           rápidas, sin infraestructura nueva);
        2. exportar el histórico a un almacén columnar (ClickHouse, o Parquet en
           almacenamiento de objetos consultado con DuckDB).

    Idempotente: la aplicación también crea las tablas al vuelo si no existen.
*/

IF OBJECT_ID('dbo.ArbitrioFactor', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ArbitrioFactor (
        ArbitrioFactorId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ArbitrioFactor PRIMARY KEY,
        EmpresaId        int            NOT NULL,
        Valor            decimal(18,4)  NOT NULL CONSTRAINT CK_ArbitrioFactor_Valor CHECK (Valor > 0),
        Moneda           nvarchar(10)   NOT NULL CONSTRAINT DF_ArbitrioFactor_Moneda  DEFAULT 'SOLES',
        VigenteDesde     datetime2(0)   NOT NULL CONSTRAINT DF_ArbitrioFactor_Vigente DEFAULT SYSDATETIME(),
        Usuario          nvarchar(100)  NULL,
        Observacion      nvarchar(250)  NULL
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ArbitrioFactor_Vigente'
                                           AND object_id = OBJECT_ID('dbo.ArbitrioFactor'))
    CREATE INDEX IX_ArbitrioFactor_Vigente
        ON dbo.ArbitrioFactor (EmpresaId, VigenteDesde DESC, ArbitrioFactorId DESC);
GO

IF OBJECT_ID('dbo.ArbitrioGeneracion', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ArbitrioGeneracion (
        ArbitrioGeneracionId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ArbitrioGeneracion PRIMARY KEY,
        EmpresaId        int            NOT NULL,
        Anno             smallint       NOT NULL,
        Mes              tinyint        NOT NULL,
        ArbitrioFactorId int            NULL,
        Factor           decimal(18,4)  NOT NULL,
        FechaEmision     date           NOT NULL,
        FechaVencimiento date           NOT NULL,
        TotalTiendas     int            NOT NULL,
        TotalMetros      decimal(18,2)  NOT NULL,
        TotalCalculado   decimal(18,2)  NOT NULL,
        TotalGenerado    decimal(18,2)  NOT NULL,
        TotalSinContrato decimal(18,2)  NOT NULL,
        Generadas        int            NOT NULL,
        YaGeneradas      int            NOT NULL,
        SinContrato      int            NOT NULL,
        SinMonto         int            NOT NULL,
        Usuario          nvarchar(100)  NULL,
        FechaRegistro    datetime2(0)   NOT NULL CONSTRAINT DF_ArbitrioGeneracion_Fecha DEFAULT SYSDATETIME()
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ArbitrioGeneracion_Periodo'
                                           AND object_id = OBJECT_ID('dbo.ArbitrioGeneracion'))
    CREATE INDEX IX_ArbitrioGeneracion_Periodo
        ON dbo.ArbitrioGeneracion (EmpresaId, Anno, Mes, ArbitrioGeneracionId DESC);
GO

IF OBJECT_ID('dbo.ArbitrioGeneracionDetalle', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ArbitrioGeneracionDetalle (
        ArbitrioGeneracionDetalleId bigint IDENTITY(1,1) NOT NULL,
        ArbitrioGeneracionId int            NOT NULL,
        EmpresaId            int            NOT NULL,
        Anno                 smallint       NOT NULL,
        Mes                  tinyint        NOT NULL,
        TiendaId             int            NOT NULL,
        Codigo               nvarchar(20)   NOT NULL,
        Piso                 nvarchar(60)   NULL,
        Reg                  int            NULL,
        Cliente              nvarchar(150)  NULL,
        Metraje              decimal(18,2)  NOT NULL,
        Factor               decimal(18,4)  NOT NULL,
        MontoCalculado       decimal(18,2)  NOT NULL,
        MontoFinal           decimal(18,2)  NOT NULL,
        Resultado            varchar(12)    NOT NULL,
        Recibo               nvarchar(10)   NULL,
        MovimientoId         int            NULL,
        CONSTRAINT PK_ArbitrioGeneracionDetalle PRIMARY KEY NONCLUSTERED (ArbitrioGeneracionDetalleId),
        CONSTRAINT FK_ArbitrioGeneracionDetalle_Generacion
            FOREIGN KEY (ArbitrioGeneracionId) REFERENCES dbo.ArbitrioGeneracion (ArbitrioGeneracionId)
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'CIX_ArbitrioGeneracionDetalle_Periodo'
                                           AND object_id = OBJECT_ID('dbo.ArbitrioGeneracionDetalle'))
    CREATE CLUSTERED INDEX CIX_ArbitrioGeneracionDetalle_Periodo
        ON dbo.ArbitrioGeneracionDetalle (EmpresaId, Anno, Mes, ArbitrioGeneracionId)
        WITH (DATA_COMPRESSION = PAGE);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ArbitrioGeneracionDetalle_Generacion'
                                           AND object_id = OBJECT_ID('dbo.ArbitrioGeneracionDetalle'))
    CREATE INDEX IX_ArbitrioGeneracionDetalle_Generacion
        ON dbo.ArbitrioGeneracionDetalle (ArbitrioGeneracionId)
        WITH (DATA_COMPRESSION = PAGE);
GO
