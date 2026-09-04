-- =============================================
-- Tabla: TipoCambioSunat
-- Descripción: Almacena el tipo de cambio USD/PEN de SUNAT,
--              consumido desde peruapi.com, un registro por día.
-- =============================================

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'TipoCambioSunat' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.TipoCambioSunat (
        TipoCambioId    INT             IDENTITY(1,1)   NOT NULL,
        Fecha           DATE            NOT NULL,
        Compra          DECIMAL(10,4)   NOT NULL,
        Venta           DECIMAL(10,4)   NOT NULL,
        Moneda          NVARCHAR(10)    NOT NULL    CONSTRAINT DF_TipoCambioSunat_Moneda  DEFAULT 'USD',
        Fuente          NVARCHAR(50)    NOT NULL    CONSTRAINT DF_TipoCambioSunat_Fuente  DEFAULT 'SUNAT',
        FechaRegistro   DATETIME2       NOT NULL    CONSTRAINT DF_TipoCambioSunat_FechaReg DEFAULT GETUTCDATE(),
        CONSTRAINT PK_TipoCambioSunat PRIMARY KEY CLUSTERED (TipoCambioId),
        CONSTRAINT UQ_TipoCambioSunat_Fecha UNIQUE (Fecha)
    );

    CREATE INDEX IX_TipoCambioSunat_Fecha ON dbo.TipoCambioSunat (Fecha DESC);

    PRINT 'Tabla TipoCambioSunat creada exitosamente.';
END
ELSE
BEGIN
    PRINT 'Tabla TipoCambioSunat ya existe, no se modifica.';
END
GO
