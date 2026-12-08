-- =============================================================================================================
-- 044 · Clave de cada pedido de cobro (07/12/2026, M-01 del CODIGO 123)
-- La pantalla de cobro crea una clave al abrirse y la repite si el envío se reintenta (doble clic, red lenta). Con la
-- misma clave la API no graba un segundo recibo: devuelve el primero. La fila se escribe en la misma transacción que el
-- cobro, así que dos envíos a la vez no pueden grabar los dos.
-- La API la crea sola al arrancar (EsquemaFase2.SqlCobroClave); este archivo queda como referencia.
-- =============================================================================================================
IF OBJECT_ID('dbo.CobroClave', 'U') IS NULL
    CREATE TABLE dbo.CobroClave (
        EmpresaId     int           NOT NULL,
        Clave         nvarchar(64)  NOT NULL,
        MovimientoId  int           NOT NULL,
        Recibo        nvarchar(30)  NOT NULL,
        FechaRegistro datetime2(0)  NOT NULL CONSTRAINT DF_CobroClave_Fecha DEFAULT (SYSDATETIME()),
        CONSTRAINT PK_CobroClave PRIMARY KEY (EmpresaId, Clave)
    );
GO
