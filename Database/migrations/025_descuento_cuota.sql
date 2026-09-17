/*
    025 — Descuentos aplicados a la deuda (dbo.DescuentoCuota)
    ------------------------------------------------------------------
    El descuento por inicio de contrato a mitad de mes (formulario dscto de FoxPro) solo se
    guardaba en dbo.Descuento y no cambiaba lo que Cobranza cobraba. Desde esta versión,
    aplicar un descuento:
      - rebaja la cuota de mantenimiento del contrato (dbo.Movimiento, cuota sin Serie),
      - rebaja SituacionActual.SaldoSoles,
      - marca dbo.Descuento como aplicado (uno por contrato, por Reg),
      - y guarda en dbo.DescuentoCuota qué cuota se rebajó, en cuánto y su importe anterior.
    Quitar el descuento devuelve el importe a la cuota y al saldo y anula el detalle.
    El cargo de CtaCte no se toca: sigue siendo el importe generado.

    Idempotente: la aplicación también crea todo esto al vuelo si falta
    (Infrastructure/Repositories/EsquemaDescuentos.cs).
*/

IF COL_LENGTH('dbo.Descuento', 'Aplicado') IS NULL
    ALTER TABLE dbo.Descuento ADD Aplicado bit NOT NULL CONSTRAINT DF_Descuento_Aplicado DEFAULT 0;
GO
IF COL_LENGTH('dbo.Descuento', 'Mes') IS NULL
    ALTER TABLE dbo.Descuento ADD Mes tinyint NULL;
GO
IF COL_LENGTH('dbo.Descuento', 'Anno') IS NULL
    ALTER TABLE dbo.Descuento ADD Anno smallint NULL;
GO
IF COL_LENGTH('dbo.Descuento', 'FechaAplicacion') IS NULL
    ALTER TABLE dbo.Descuento ADD FechaAplicacion datetime2(0) NULL;   -- UTC
GO
IF COL_LENGTH('dbo.Descuento', 'Usuario') IS NULL
    ALTER TABLE dbo.Descuento ADD Usuario nvarchar(100) NULL;
GO

IF OBJECT_ID('dbo.DescuentoCuota', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.DescuentoCuota (
        DescuentoCuotaId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_DescuentoCuota PRIMARY KEY,
        DescuentoId      int            NOT NULL
            CONSTRAINT FK_DescuentoCuota_Descuento REFERENCES dbo.Descuento (DescuentoId),
        EmpresaId        int            NOT NULL,
        CuotaId          int            NOT NULL,   -- Movimiento.MovimientoId de la cuota
        Mes              tinyint        NULL,
        Anno             smallint       NULL,
        MontoAntes       decimal(18,2)  NOT NULL,   -- importe de la cuota antes del descuento
        Descuento        decimal(18,2)  NOT NULL
            CONSTRAINT CK_DescuentoCuota_Descuento CHECK (Descuento > 0),
        CerroCuota       bit            NOT NULL CONSTRAINT DF_DescuentoCuota_CerroCuota DEFAULT 0,
        ReciboCierre     nvarchar(40)   NULL,       -- recibo con que se canceló si el descuento la saldó
        Usuario          nvarchar(100)  NULL,
        FechaRegistro    datetime2(0)   NOT NULL CONSTRAINT DF_DescuentoCuota_Fecha DEFAULT SYSUTCDATETIME(),
        Anulado          bit            NOT NULL CONSTRAINT DF_DescuentoCuota_Anulado DEFAULT 0,
        FechaAnu         datetime2(0)   NULL,
        UsuarioAnu       nvarchar(100)  NULL
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_DescuentoCuota_Cuota'
                                           AND object_id = OBJECT_ID('dbo.DescuentoCuota'))
    CREATE INDEX IX_DescuentoCuota_Cuota ON dbo.DescuentoCuota (EmpresaId, CuotaId, Anulado) INCLUDE (Descuento);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_DescuentoCuota_Descuento'
                                           AND object_id = OBJECT_ID('dbo.DescuentoCuota'))
    CREATE INDEX IX_DescuentoCuota_Descuento ON dbo.DescuentoCuota (DescuentoId, Anulado);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Descuento_Reg'
                                           AND object_id = OBJECT_ID('dbo.Descuento'))
    CREATE INDEX IX_Descuento_Reg ON dbo.Descuento (EmpresaId, Reg);
GO
