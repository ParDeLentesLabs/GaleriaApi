-- ============================================================
-- 039 — Registro de la anulación de recibos (cobros y egresos de caja)
--
-- D-03 de la auditoría del 13/10/2026: anular un recibo solo dejaba Estado = 0 y el día de la anulación (FechaAnu, sin hora). No quedaba
-- quién lo anuló, a qué hora ni por qué, ni qué cuotas volvieron a deberse. Ahora cada anulación deja su registro: quién, cuándo (hora de
-- Lima), por qué y el detalle de las cuotas que se reabrieron.
--
-- La API lo aplica sola al arrancar (EsquemaFase2.AsegurarAsync); este archivo es el equivalente para aplicarlo a mano.
-- Es idempotente. La hora es la de Lima, como la muestra la pantalla. Los recibos anulados antes de esta migración no tienen registro:
-- las pantallas los muestran sin quién ni por qué.
-- ============================================================

SET NOCOUNT ON;
GO

IF OBJECT_ID('dbo.ReciboAnulacion', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ReciboAnulacion (
        ReciboAnulacionId int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_ReciboAnulacion PRIMARY KEY,
        EmpresaId         int            NOT NULL,
        MovimientoId      int            NOT NULL,   -- el recibo anulado (dbo.Movimiento)
        Op                nvarchar(5)    NOT NULL,   -- I = cobro, EC = egreso de caja
        Recibo            nvarchar(30)   NOT NULL,
        Tienda            nvarchar(40)   NULL,
        Reg               int            NULL,
        Grupo             nvarchar(30)   NULL,
        Monto             decimal(18,2)  NOT NULL,   -- en su moneda
        Moneda            nvarchar(20)   NULL,
        CuotasReabiertas  int            NOT NULL,
        PagosAnulados     int            NOT NULL,
        Motivo            nvarchar(400)  NULL,       -- la pantalla lo exige; el API lo acepta vacío por las pantallas anteriores
        Detalle           nvarchar(max)  NULL,       -- JSON: las cuotas (periodo, importe aplicado) que el recibo había pagado
        Usuario           nvarchar(100)  NULL,
        UsuarioId         int            NULL,
        FechaRegistro     datetime2(3)   NOT NULL    -- hora de Lima, al milisegundo: varias anulaciones caben en un segundo y hay que saber cuál fue antes
            CONSTRAINT DF_ReciboAnulacion_Fecha DEFAULT (CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime2(3)))
    );
    CREATE INDEX IX_ReciboAnulacion_Movimiento ON dbo.ReciboAnulacion (EmpresaId, MovimientoId);
    CREATE INDEX IX_ReciboAnulacion_Tienda ON dbo.ReciboAnulacion (EmpresaId, Tienda, Reg);
END
GO
