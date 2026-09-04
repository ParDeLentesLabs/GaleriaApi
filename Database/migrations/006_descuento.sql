-- Migration 006: Tabla dbo.Descuento
-- Equivalente a dscto.DBF de FoxPro
-- Almacena descuentos fijos por tienda (mantenimiento y arbitrios)

IF NOT EXISTS (
    SELECT 1 FROM INFORMATION_SCHEMA.TABLES
    WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = 'Descuento'
)
BEGIN
    CREATE TABLE dbo.Descuento (
        DescuentoId    INT           NOT NULL IDENTITY(1,1) PRIMARY KEY,
        EmpresaId      INT           NOT NULL,
        Tienda         NVARCHAR(20)  NOT NULL,
        Reg            INT           NULL,
        Inquilino      NVARCHAR(60)  NULL,
        FechaInicio    DATE          NULL,
        DescuentoMant  DECIMAL(10,2) NOT NULL DEFAULT 0,   -- descuento sobre mantenimiento (S/)
        DescuentoArb   DECIMAL(10,2) NOT NULL DEFAULT 0,   -- descuento sobre arbitrios (S/)
        Total          AS (DescuentoMant + DescuentoArb),  -- columna calculada
        PagoMensual    DECIMAL(10,2) NULL,                 -- cuota mensual del inquilino
        TotalMensual   DECIMAL(10,2) NULL,                 -- total sin descuento
        Activo         BIT           NOT NULL DEFAULT 1,
        FechaCreacion  DATETIME      NOT NULL DEFAULT GETDATE(),
        FechaModificacion DATETIME   NULL,
        CONSTRAINT FK_Descuento_Empresa FOREIGN KEY (EmpresaId) REFERENCES dbo.Empresa(EmpresaId)
    );

    CREATE INDEX IX_Descuento_EmpresaId ON dbo.Descuento (EmpresaId);
    CREATE INDEX IX_Descuento_Tienda    ON dbo.Descuento (EmpresaId, Tienda);

    PRINT 'Tabla dbo.Descuento creada.';
END
ELSE
    PRINT 'Tabla dbo.Descuento ya existe.';
