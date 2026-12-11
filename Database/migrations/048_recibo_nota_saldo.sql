-- Migración 048 (10/12/2026, P-03 del inventario de reportes): nota del recibo de cobro y saldo que queda después del cobro.
-- Movimiento.Nota: la «Nota interna» de Cobranza (FoxPro la imprimía en el recibo; la web la perdía).
-- Movimiento.SaldoQueda: lo que el contrato quedó debiendo en ese concepto (alquiler o mantenimiento) después del cobro;
-- el recibo dice CANCELADO si llega a 0, como FoxPro (iif(xsal - xxmonto <= 0, "CANCELADO", "")). Los recibos de antes, NULL.
-- La API la aplica sola al arrancar (EsquemaFase2); este archivo queda como referencia.
IF COL_LENGTH('dbo.Movimiento', 'Nota') IS NULL ALTER TABLE dbo.Movimiento ADD Nota nvarchar(300) NULL;
GO
IF COL_LENGTH('dbo.Movimiento', 'SaldoQueda') IS NULL ALTER TABLE dbo.Movimiento ADD SaldoQueda decimal(18,2) NULL;
GO
