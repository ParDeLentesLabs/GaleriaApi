-- 040 · Módulo «Cobros y Anulaciones»: el reporte que cruza lo cobrado en un período con lo anulado (cuánto se anuló, por día,
-- concepto y cajero, y qué anulados volvieron a cobrarse). Es un reporte más dentro de Reportes (38), con el mismo Id en todas
-- las bases porque el controlador lo pide por Id: [Modulo(4028)].
--
-- La API lo hace sola al arrancar (RolesSeeder.SembrarModuloCobrosAnulacionesAsync); este script es el equivalente para
-- correrlo a mano. Se crea una sola vez y se reparte a los roles que ya ven «Recibos Anulados» (4016): es un reporte de
-- auditoría. Desde entonces manda la pantalla de Accesos: un rol que lo pierda no lo recupera.
SET NOCOUNT ON;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE ModuloId = 4028 OR Url = N'/reportes/cobros-anulaciones')
BEGIN
    SET IDENTITY_INSERT dbo.Modulos ON;
    INSERT INTO dbo.Modulos (ModuloId, Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (4028, N'Cobros y Anulaciones', 38, N'/reportes/cobros-anulaciones', N'bi-arrow-left-right', 14, 1, 1);
    SET IDENTITY_INSERT dbo.Modulos OFF;

    INSERT INTO dbo.RoleModulos (RoleId, ModuloId, PermiteVer, FechaAsignacion)
    SELECT DISTINCT rm.RoleId, 4028, 1, SYSUTCDATETIME()
    FROM dbo.RoleModulos rm
    WHERE rm.ModuloId = 4016;

    PRINT 'Módulo Cobros y Anulaciones creado (4028) y repartido a los roles que ven Recibos Anulados.';
END
ELSE
    PRINT 'El módulo Cobros y Anulaciones ya existe: no se toca.';
GO

-- Verificación: el módulo y quién lo tiene.
SELECT m.ModuloId, m.Nombre, m.Url, m.Orden, m.Habilitado, r.Name AS Rol
FROM dbo.Modulos m
LEFT JOIN dbo.RoleModulos rm ON rm.ModuloId = m.ModuloId
LEFT JOIN dbo.Roles r ON r.RoleId = rm.RoleId
WHERE m.ModuloId = 4028
ORDER BY r.Name;
GO
