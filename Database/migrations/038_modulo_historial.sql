-- 038 · Módulo «Historial»: el historial de un cliente o de una tienda (contratos incluidos los anulados, cobros, cuotas,
-- descuentos y memorándums). Es una raíz directa del menú, como Tiendas (5013) y Contratos (5014), con el mismo Id en todas
-- las bases porque el controlador lo pide por Id: [Modulo(5016)].
--
-- La API lo hace sola al arrancar (RolesSeeder.SembrarModuloHistorialAsync); este script es el equivalente para correrlo a
-- mano. Se crea una sola vez y se reparte a los roles que ya ven el padrón (módulo 13); desde entonces manda la pantalla de
-- Accesos: un rol que lo pierda no lo recupera.
SET NOCOUNT ON;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE ModuloId = 5016 OR Url = N'/historial')
BEGIN
    SET IDENTITY_INSERT dbo.Modulos ON;
    INSERT INTO dbo.Modulos (ModuloId, Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (5016, N'Historial', NULL, N'/historial', N'bi-clock-history', 5, 1, 1);
    SET IDENTITY_INSERT dbo.Modulos OFF;

    INSERT INTO dbo.RoleModulos (RoleId, ModuloId, PermiteVer, FechaAsignacion)
    SELECT DISTINCT rm.RoleId, 5016, 1, SYSUTCDATETIME()
    FROM dbo.RoleModulos rm
    WHERE rm.ModuloId = 13;

    PRINT 'Módulo Historial creado (5016) y repartido a los roles que ven el padrón.';
END
ELSE
    PRINT 'El módulo Historial ya existe: no se toca.';
GO

-- Verificación: el módulo y quién lo tiene.
SELECT m.ModuloId, m.Nombre, m.Url, m.Orden, m.Habilitado, r.Name AS Rol
FROM dbo.Modulos m
LEFT JOIN dbo.RoleModulos rm ON rm.ModuloId = m.ModuloId
LEFT JOIN dbo.Roles r ON r.RoleId = rm.RoleId
WHERE m.ModuloId = 5016
ORDER BY r.Name;
GO
