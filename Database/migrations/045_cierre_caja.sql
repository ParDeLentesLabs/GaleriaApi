-- =============================================================================================================
-- 045 · Cierre de caja por día (07/12/2026, revisión funcional; decisión del usuario)
-- La caja de un día la cierra la administración («Cerrar caja del día», en Reportes → Movimiento de Caja) o, si nadie
-- lo hace, el cierre automático a las 00:00 de Lima (CierreCajaHostedService). Se guardan los totales de ese momento.
-- Un día cerrado solo cambia por la administración y con motivo: cada cambio queda en CajaReapertura.
-- La API crea las tablas sola al arrancar (EsquemaFase2.SqlCajaCierre / SqlCajaReapertura); este archivo es referencia.
-- =============================================================================================================
IF OBJECT_ID('dbo.CajaCierre', 'U') IS NULL
    CREATE TABLE dbo.CajaCierre (
        EmpresaId      int            NOT NULL,
        Fecha          date           NOT NULL,
        Automatico     bit            NOT NULL,
        UsuarioId      int            NULL,
        Usuario        nvarchar(100)  NULL,
        IngresoSoles   decimal(18,2)  NOT NULL,
        SalidaSoles    decimal(18,2)  NOT NULL,
        IngresoDolares decimal(18,2)  NOT NULL,
        SalidaDolares  decimal(18,2)  NOT NULL,
        Recibos        int            NOT NULL,
        FechaRegistro  datetime2(0)   NOT NULL
            CONSTRAINT DF_CajaCierre_Fecha DEFAULT (CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime2(0))),
        CONSTRAINT PK_CajaCierre PRIMARY KEY (EmpresaId, Fecha)
    );
GO
IF OBJECT_ID('dbo.CajaReapertura', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.CajaReapertura (
        CajaReaperturaId int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_CajaReapertura PRIMARY KEY,
        EmpresaId        int            NOT NULL,
        Fecha            date           NOT NULL,
        Accion           nvarchar(20)   NOT NULL,   -- COBRO, ANULACION, EGRESO, ANULACION_EGRESO
        Recibo           nvarchar(30)   NULL,
        Motivo           nvarchar(400)  NOT NULL,
        UsuarioId        int            NULL,
        Usuario          nvarchar(100)  NULL,
        FechaRegistro    datetime2(3)   NOT NULL
            CONSTRAINT DF_CajaReapertura_Fecha DEFAULT (CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime2(3)))
    );
    CREATE INDEX IX_CajaReapertura_Fecha ON dbo.CajaReapertura (EmpresaId, Fecha);
END
GO
