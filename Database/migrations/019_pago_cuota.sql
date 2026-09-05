/*
    019 — Pagos parciales de cuotas (dbo.PagoCuota)
    ------------------------------------------------------------------
    Registra cuánto de cada cuota (dbo.Movimiento con Serie NULL y Mes informado)
    se cubrió con cada recibo (dbo.Movimiento con Serie). Permite:
      - pagar una cuota en varias veces (pago parcial) manteniendo su saldo,
      - mostrar el historial real de pagos por cuota en el recibo del cliente,
      - revertir correctamente la aplicación cuando se anula un recibo.

    Saldo de una cuota = Monto de la cuota − SUM(PagoCuota.Monto WHERE Anulado = 0).
    La cuota solo pasa a Estado = 1 (cancelada) cuando su saldo llega a cero.

    Idempotente: la aplicación también la crea al vuelo si no existe.
*/

IF OBJECT_ID('dbo.PagoCuota', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PagoCuota (
        PagoCuotaId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PagoCuota PRIMARY KEY,
        EmpresaId   int            NOT NULL,
        CuotaId     int            NOT NULL,   -- Movimiento.MovimientoId de la cuota
        ReciboId    int            NOT NULL,   -- Movimiento.MovimientoId del recibo
        Recibo      nvarchar(20)   NULL,       -- número de recibo (trazabilidad)
        Monto       decimal(18,2)  NOT NULL,   -- en la moneda de la cuota
        Moneda      nvarchar(10)   NOT NULL CONSTRAINT DF_PagoCuota_Moneda DEFAULT 'SOLES',
        Fecha       datetime       NOT NULL CONSTRAINT DF_PagoCuota_Fecha  DEFAULT GETDATE(),
        Usuario     nvarchar(100)  NULL,
        Anulado     bit            NOT NULL CONSTRAINT DF_PagoCuota_Anulado DEFAULT 0,
        FechaAnu    datetime       NULL
    );

    CREATE INDEX IX_PagoCuota_Cuota  ON dbo.PagoCuota (EmpresaId, CuotaId, Anulado);
    CREATE INDEX IX_PagoCuota_Recibo ON dbo.PagoCuota (EmpresaId, ReciboId);
END;
GO

/*
    Backfill de los pagos ya registrados antes de esta migración:
    las cuotas canceladas (Estado = 1) llevan el número de recibo que las canceló,
    pero no existía el detalle de cuánto se aplicó a cada una. Se asume el monto
    completo de la cuota, que es lo que hacía el flujo anterior.
*/
INSERT INTO dbo.PagoCuota (EmpresaId, CuotaId, ReciboId, Recibo, Monto, Moneda, Fecha, Usuario, Anulado)
SELECT
    c.EmpresaId,
    c.MovimientoId,
    r.MovimientoId,
    c.Recibo,
    CASE WHEN UPPER(ISNULL(c.Moneda, 'SOLES')) = 'SOLES'
         THEN ISNULL(c.MontoS, ISNULL(c.MontoD, 0))
         ELSE ISNULL(NULLIF(c.MontoD, 0), ISNULL(c.MontoS, 0)) END,
    UPPER(ISNULL(c.Moneda, 'SOLES')),
    ISNULL(r.Fecha, c.Fecha),
    r.Usuario,
    0
FROM dbo.Movimiento c
JOIN dbo.Movimiento r
  ON r.EmpresaId = c.EmpresaId
 AND LTRIM(RTRIM(r.Recibo)) = LTRIM(RTRIM(c.Recibo))
 AND r.Serie IS NOT NULL
WHERE c.Serie IS NULL
  AND c.Mes IS NOT NULL
  AND c.Recibo IS NOT NULL
  AND ISNULL(c.Estado, 0) = 1
  AND NOT EXISTS (
        SELECT 1 FROM dbo.PagoCuota pc
        WHERE pc.EmpresaId = c.EmpresaId AND pc.CuotaId = c.MovimientoId);
GO
