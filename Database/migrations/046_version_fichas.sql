-- Migración 046 (10/12/2026, S-32 de la auditoría multi-galería): versión de las fichas que se editan en pantalla.
-- SQL Server cambia la rowversion sola en cada UPDATE. La API la entrega al leer (CONVERT(bigint, RowVersion) AS Version) y,
-- al guardar, si ya no es la que se leyó, responde 409 FICHA_CAMBIADA sin pisar el cambio de otra persona.
-- La API la aplica sola al arrancar (EsquemaFase2); este archivo queda como referencia.
IF COL_LENGTH('dbo.Padron', 'RowVersion') IS NULL ALTER TABLE dbo.Padron ADD RowVersion rowversion;
GO
IF COL_LENGTH('dbo.Inquilino', 'RowVersion') IS NULL ALTER TABLE dbo.Inquilino ADD RowVersion rowversion;
GO
IF COL_LENGTH('dbo.Tienda', 'RowVersion') IS NULL ALTER TABLE dbo.Tienda ADD RowVersion rowversion;
GO
IF COL_LENGTH('dbo.Piso', 'RowVersion') IS NULL ALTER TABLE dbo.Piso ADD RowVersion rowversion;
GO
