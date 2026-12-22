-- Migración 047 (10/12/2026, S-30 de la auditoría multi-galería): el rol es de la persona en cada galería.
-- UsuarioRoles.EmpresaId NULL = el rol vale en todas las galerías de la persona (así quedan los roles de antes y el de
-- SuperAdmin); con galería, solo en esa. Al elegir galería, el token lleva los roles, los módulos y la marca de solo
-- lectura de esa galería. Un administrador cambia el rol en su galería; en las otras la persona conserva el que tiene.
-- La API la aplica sola al arrancar (EsquemaFase2); este archivo queda como referencia.
IF COL_LENGTH('dbo.UsuarioRoles', 'EmpresaId') IS NULL ALTER TABLE dbo.UsuarioRoles ADD EmpresaId int NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_UsuarioRoles_Usuario_Empresa' AND object_id = OBJECT_ID('dbo.UsuarioRoles'))
    CREATE INDEX IX_UsuarioRoles_Usuario_Empresa ON dbo.UsuarioRoles (UsuarioId, EmpresaId) INCLUDE (RolId);
GO
