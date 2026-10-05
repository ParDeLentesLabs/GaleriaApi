-- ============================================================
-- 037 — Anulación de contratos con su registro
--
-- N-01  Eliminar un contrato era un borrado lógico que no miraba cuotas, cobros ni deuda: las cuotas pendientes quedaban
--       huérfanas. Ahora un contrato se anula (POST api/padron/{id}/anular): sin cobros se quitan sus cuotas y cargos
--       pendientes en el mismo acto; con cobros no se anula. Cada anulación deja quién, cuándo y por qué, y el detalle de
--       lo que se quitó.
--
-- La API lo aplica sola al arrancar (EsquemaFase2.AsegurarAsync); este archivo es el equivalente para aplicarlo a mano.
-- Es idempotente. La hora es la de Lima, como la muestra la pantalla.
-- ============================================================

SET NOCOUNT ON;
GO

IF OBJECT_ID('dbo.ContratoAnulacion', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ContratoAnulacion (
        ContratoAnulacionId int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_ContratoAnulacion PRIMARY KEY,
        EmpresaId           int            NOT NULL,
        PadronId            int            NOT NULL,
        Reg                 int            NULL,
        Tienda              nvarchar(40)   NOT NULL,
        Inquilino           nvarchar(200)  NULL,
        SituacionAnterior   nvarchar(20)   NULL,
        FechaInicio         date           NULL,
        FechaFin            date           NULL,
        PagoMensual         decimal(18,2)  NULL,
        Moneda              nvarchar(20)   NULL,
        Motivo              nvarchar(400)  NOT NULL,
        CuotasQuitadas      int            NOT NULL,
        CargosQuitados      int            NOT NULL,
        TotalSoles          decimal(18,2)  NOT NULL,
        TotalDolares        decimal(18,2)  NOT NULL,
        Detalle             nvarchar(max)  NULL,
        Usuario             nvarchar(100)  NULL,
        FechaRegistro       datetime2(0)   NOT NULL
            CONSTRAINT DF_ContratoAnulacion_Fecha DEFAULT (CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime2(0)))
    );
    CREATE INDEX IX_ContratoAnulacion_Padron ON dbo.ContratoAnulacion (EmpresaId, PadronId);
    CREATE INDEX IX_ContratoAnulacion_Tienda ON dbo.ContratoAnulacion (EmpresaId, Tienda);
END
GO
