-- =============================================================
-- HU4 – Módulo "Detalle de Ingresos" en dbo.Modulos
-- Base de datos: GaleriaDev
-- Fecha        : 2026-05-30
-- Descripción  : Inserta el submódulo Reportes > Detalle de Ingresos
--                y lo asigna al rol SuperAdmin (RoleId=13).
--                Nuevo ModuloId asignado por IDENTITY: 3013
-- =============================================================

USE GaleriaDev;
GO

-- 1. Insertar módulo (sólo si no existe)
IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/reportes/detalle-ingresos')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Detalle de Ingresos', 38, N'/reportes/detalle-ingresos',
            N'bi-list-columns-reverse', 4, 1, 1);
    PRINT CONCAT('Módulo insertado con ID = ', SCOPE_IDENTITY());
END
ELSE
    PRINT 'Módulo ya existía, no se insertó.';
GO

-- 2. Asignar a SuperAdmin (RoleId=13) si no está asignado
DECLARE @ModuloId INT = (SELECT ModuloId FROM dbo.Modulos WHERE Url = N'/reportes/detalle-ingresos');

IF NOT EXISTS (SELECT 1 FROM dbo.RoleModulos WHERE RoleId = 13 AND ModuloId = @ModuloId)
BEGIN
    INSERT INTO dbo.RoleModulos (RoleId, ModuloId, PermiteVer, FechaAsignacion)
    VALUES (13, @ModuloId, 1, GETUTCDATE());
    PRINT 'RoleModulos: asignado a SuperAdmin (RoleId=13).';
END
ELSE
    PRINT 'Ya estaba asignado a SuperAdmin.';
GO

-- 3. Verificación
SELECT ModuloId, Nombre, Url, ParentModuloId, Orden, Icono, Habilitado
FROM dbo.Modulos WHERE ParentModuloId = 38 ORDER BY Orden;
GO
