-- =============================================================================================================
-- 042 · Autoría de cada versión de la plantilla del contrato (05/11/2026)
-- La plantilla ahora la editan también los administradores de la galería: cada versión guarda quién la hizo y
-- desde dónde. La API lo aplica sola al arrancar (EsquemaFase2.SqlAjustes); este archivo queda como referencia.
--   UsuarioId     el usuario de la sesión (Usuario ya guardaba su nombre)
--   Rol           SuperAdmin o AdminGaleria
--   Ip            la IP con que llegó el pedido (la pública de la oficina o del celular; la que ve el servidor)
--   Navegador     el User-Agent (navegador y sistema)
--   EquipoNombre  el nombre que se le puso al equipo en ese navegador (el navegador no deja leer el de la PC)
--   EquipoId      identificador que crea el sistema en ese navegador: distingue equipos que comparten la IP
-- Las versiones de antes quedan con NULL.
-- =============================================================================================================
IF COL_LENGTH('dbo.PlantillaContratoVersion', 'UsuarioId') IS NULL
    ALTER TABLE dbo.PlantillaContratoVersion ADD UsuarioId int NULL;
GO
IF COL_LENGTH('dbo.PlantillaContratoVersion', 'Rol') IS NULL
    ALTER TABLE dbo.PlantillaContratoVersion ADD Rol nvarchar(40) NULL;
GO
IF COL_LENGTH('dbo.PlantillaContratoVersion', 'Ip') IS NULL
    ALTER TABLE dbo.PlantillaContratoVersion ADD Ip nvarchar(64) NULL;
GO
IF COL_LENGTH('dbo.PlantillaContratoVersion', 'Navegador') IS NULL
    ALTER TABLE dbo.PlantillaContratoVersion ADD Navegador nvarchar(400) NULL;
GO
IF COL_LENGTH('dbo.PlantillaContratoVersion', 'EquipoNombre') IS NULL
    ALTER TABLE dbo.PlantillaContratoVersion ADD EquipoNombre nvarchar(60) NULL;
GO
IF COL_LENGTH('dbo.PlantillaContratoVersion', 'EquipoId') IS NULL
    ALTER TABLE dbo.PlantillaContratoVersion ADD EquipoId nvarchar(40) NULL;
GO
