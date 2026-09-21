/*
    031 — Impuesto de arrendamiento como FoxPro
    ------------------------------------------------------------------
    El módulo Impuestos de FoxPro (arren.scx, cuadro2.scx, cuadro4.scx) declaraba los contratos
    vigentes con su pago mensual, redondeaba a soles enteros hacia arriba y guardaba, por cada
    tienda, el pago a SUNAT. Para hacer lo mismo:

      PeriodosImpuesto  + FechaVencimiento (periodo.DBF «VCTO.»), TipoCambio (iconsta.tc, el del
                          período) y FechaEmision (arren.fecha_emi).
      Arrendamiento     + Reg, Documento (RUC o DNI), Metraje, Upe, Moneda, Monto (pago mensual en su
                          moneda), TipoCambio, Porcentaje, NumeroOrden, FechaPago, Interes,
                          ImportePagado y Orden (orden de los pisos al grabar).

    La API lo aplica sola al arrancar (EsquemaFase2). Este archivo es la referencia para correrlo
    a mano. Idempotente.
*/

SET NOCOUNT ON;
GO

IF OBJECT_ID('dbo.PeriodosImpuesto', 'U') IS NOT NULL AND COL_LENGTH('dbo.PeriodosImpuesto', 'FechaVencimiento') IS NULL
    ALTER TABLE dbo.PeriodosImpuesto ADD FechaVencimiento date NULL;
GO
IF OBJECT_ID('dbo.PeriodosImpuesto', 'U') IS NOT NULL AND COL_LENGTH('dbo.PeriodosImpuesto', 'TipoCambio') IS NULL
    ALTER TABLE dbo.PeriodosImpuesto ADD TipoCambio decimal(10,3) NULL;
GO
IF OBJECT_ID('dbo.PeriodosImpuesto', 'U') IS NOT NULL AND COL_LENGTH('dbo.PeriodosImpuesto', 'FechaEmision') IS NULL
    ALTER TABLE dbo.PeriodosImpuesto ADD FechaEmision date NULL;
GO

IF OBJECT_ID('dbo.Arrendamiento', 'U') IS NOT NULL AND COL_LENGTH('dbo.Arrendamiento', 'Reg') IS NULL
    ALTER TABLE dbo.Arrendamiento ADD Reg int NULL;
GO
IF OBJECT_ID('dbo.Arrendamiento', 'U') IS NOT NULL AND COL_LENGTH('dbo.Arrendamiento', 'Documento') IS NULL
    ALTER TABLE dbo.Arrendamiento ADD Documento nvarchar(15) NOT NULL CONSTRAINT DF_Arrendamiento_Documento DEFAULT (N'');
GO
IF OBJECT_ID('dbo.Arrendamiento', 'U') IS NOT NULL AND COL_LENGTH('dbo.Arrendamiento', 'Metraje') IS NULL
    ALTER TABLE dbo.Arrendamiento ADD Metraje decimal(10,2) NULL;
GO
IF OBJECT_ID('dbo.Arrendamiento', 'U') IS NOT NULL AND COL_LENGTH('dbo.Arrendamiento', 'Upe') IS NULL
    ALTER TABLE dbo.Arrendamiento ADD Upe nvarchar(30) NOT NULL CONSTRAINT DF_Arrendamiento_Upe DEFAULT (N'');
GO
IF OBJECT_ID('dbo.Arrendamiento', 'U') IS NOT NULL AND COL_LENGTH('dbo.Arrendamiento', 'Moneda') IS NULL
    ALTER TABLE dbo.Arrendamiento ADD Moneda nvarchar(10) NOT NULL CONSTRAINT DF_Arrendamiento_Moneda DEFAULT (N'SOLES');
GO
IF OBJECT_ID('dbo.Arrendamiento', 'U') IS NOT NULL AND COL_LENGTH('dbo.Arrendamiento', 'Monto') IS NULL
    ALTER TABLE dbo.Arrendamiento ADD Monto decimal(12,2) NOT NULL CONSTRAINT DF_Arrendamiento_Monto DEFAULT (0);
GO
IF OBJECT_ID('dbo.Arrendamiento', 'U') IS NOT NULL AND COL_LENGTH('dbo.Arrendamiento', 'TipoCambio') IS NULL
    ALTER TABLE dbo.Arrendamiento ADD TipoCambio decimal(10,3) NOT NULL CONSTRAINT DF_Arrendamiento_TipoCambio DEFAULT (0);
GO
IF OBJECT_ID('dbo.Arrendamiento', 'U') IS NOT NULL AND COL_LENGTH('dbo.Arrendamiento', 'Porcentaje') IS NULL
    ALTER TABLE dbo.Arrendamiento ADD Porcentaje decimal(5,2) NOT NULL CONSTRAINT DF_Arrendamiento_Porcentaje DEFAULT (0);
GO
IF OBJECT_ID('dbo.Arrendamiento', 'U') IS NOT NULL AND COL_LENGTH('dbo.Arrendamiento', 'NumeroOrden') IS NULL
    ALTER TABLE dbo.Arrendamiento ADD NumeroOrden nvarchar(15) NOT NULL CONSTRAINT DF_Arrendamiento_NumeroOrden DEFAULT (N'');
GO
IF OBJECT_ID('dbo.Arrendamiento', 'U') IS NOT NULL AND COL_LENGTH('dbo.Arrendamiento', 'FechaPago') IS NULL
    ALTER TABLE dbo.Arrendamiento ADD FechaPago date NULL;
GO
IF OBJECT_ID('dbo.Arrendamiento', 'U') IS NOT NULL AND COL_LENGTH('dbo.Arrendamiento', 'Interes') IS NULL
    ALTER TABLE dbo.Arrendamiento ADD Interes decimal(12,2) NOT NULL CONSTRAINT DF_Arrendamiento_Interes DEFAULT (0);
GO
IF OBJECT_ID('dbo.Arrendamiento', 'U') IS NOT NULL AND COL_LENGTH('dbo.Arrendamiento', 'ImportePagado') IS NULL
    ALTER TABLE dbo.Arrendamiento ADD ImportePagado decimal(12,2) NOT NULL CONSTRAINT DF_Arrendamiento_ImportePagado DEFAULT (0);
GO
IF OBJECT_ID('dbo.Arrendamiento', 'U') IS NOT NULL AND COL_LENGTH('dbo.Arrendamiento', 'Orden') IS NULL
    ALTER TABLE dbo.Arrendamiento ADD Orden int NULL;
GO
