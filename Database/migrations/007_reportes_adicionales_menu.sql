-- ============================================================
-- Migración 007: Módulos de Reportes adicionales + fix Impuestos
-- Módulos raíz:
--   38 = Reportes
--   42 = Impuestos
-- SuperAdmin RoleId = 13
-- Ejecutar en GaleriaDev y GaleriaQA
-- ============================================================

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

-- ── FASE 1: Deshabilitar/eliminar entradas incorrectas de Impuestos ──────────
-- Si existen entradas con URLs /impuestos/configurar o /impuestos/consultar
-- (nombres viejos del sistema), las deshabilitamos.
UPDATE dbo.Modulos
SET Habilitado = 0
WHERE Url IN (N'/impuestos/configurar', N'/impuestos/consultar')
  AND ParentModuloId = 42;

PRINT CONCAT('Módulos Impuestos incorrectos deshabilitados: ', @@ROWCOUNT);
GO

-- ── FASE 2: Asegurar que los 6 módulos correctos de Impuestos existan ────────
-- (Idempotente — ya los crea migration 004 si no existen)

IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/constantes' AND Habilitado = 1)
BEGIN
    IF EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/constantes')
        UPDATE dbo.Modulos SET Habilitado = 1 WHERE Url = N'/impuestos/constantes';
    ELSE
        INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
        VALUES (N'Constantes', 42, N'/impuestos/constantes', N'bi-gear-fill', 10, 1, 1);
    PRINT 'Módulo Impuestos/Constantes OK';
END

IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/periodos' AND Habilitado = 1)
BEGIN
    IF EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/periodos')
        UPDATE dbo.Modulos SET Habilitado = 1 WHERE Url = N'/impuestos/periodos';
    ELSE
        INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
        VALUES (N'Periodos', 42, N'/impuestos/periodos', N'bi-calendar3', 20, 1, 1);
    PRINT 'Módulo Impuestos/Periodos OK';
END

IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/generar' AND Habilitado = 1)
BEGIN
    IF EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/generar')
        UPDATE dbo.Modulos SET Habilitado = 1 WHERE Url = N'/impuestos/generar';
    ELSE
        INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
        VALUES (N'Generar Impuesto', 42, N'/impuestos/generar', N'bi-lightning-charge', 30, 1, 1);
    PRINT 'Módulo Impuestos/Generar OK';
END

IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/sunat' AND Habilitado = 1)
BEGIN
    IF EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/sunat')
        UPDATE dbo.Modulos SET Habilitado = 1 WHERE Url = N'/impuestos/sunat';
    ELSE
        INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
        VALUES (N'Datos SUNAT', 42, N'/impuestos/sunat', N'bi-bank', 40, 1, 1);
    PRINT 'Módulo Impuestos/Sunat OK';
END

IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/por-periodo' AND Habilitado = 1)
BEGIN
    IF EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/por-periodo')
        UPDATE dbo.Modulos SET Habilitado = 1 WHERE Url = N'/impuestos/por-periodo';
    ELSE
        INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
        VALUES (N'Consulta por Periodo', 42, N'/impuestos/por-periodo', N'bi-table', 50, 1, 1);
    PRINT 'Módulo Impuestos/PorPeriodo OK';
END

IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/reporte' AND Habilitado = 1)
BEGIN
    IF EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/reporte')
        UPDATE dbo.Modulos SET Habilitado = 1 WHERE Url = N'/impuestos/reporte';
    ELSE
        INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
        VALUES (N'Reporte de Impuestos', 42, N'/impuestos/reporte', N'bi-file-earmark-bar-graph', 60, 1, 1);
    PRINT 'Módulo Impuestos/Reporte OK';
END
GO

-- ── FASE 3: Nuevos módulos de Reportes ───────────────────────────────────────

IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/reportes/ventas')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Reporte de Ventas', 38, N'/reportes/ventas', N'bi-graph-up-arrow', 5, 1, 1);
    PRINT CONCAT('Módulo Reportes/Ventas creado: ', SCOPE_IDENTITY());
END

IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/reportes/ocupacion')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Reporte de Ocupación', 38, N'/reportes/ocupacion', N'bi-building-check', 6, 1, 1);
    PRINT CONCAT('Módulo Reportes/Ocupacion creado: ', SCOPE_IDENTITY());
END

IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/reportes/ganancias')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Reporte de Ganancias', 38, N'/reportes/ganancias', N'bi-cash-coin', 7, 1, 1);
    PRINT CONCAT('Módulo Reportes/Ganancias creado: ', SCOPE_IDENTITY());
END

IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/reportes/detalle-ingresos')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Detalle de Ingresos', 38, N'/reportes/detalle-ingresos', N'bi-list-columns-reverse', 8, 1, 1);
    PRINT CONCAT('Módulo Reportes/DetalleIngresos creado: ', SCOPE_IDENTITY());
END

IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/reportes/acumulado-ingresos')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Acumulado de Ingresos', 38, N'/reportes/acumulado-ingresos', N'bi-bar-chart-line', 60, 1, 1);
    PRINT CONCAT('Módulo Reportes/AcumuladoIngresos creado: ', SCOPE_IDENTITY());
END

IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/reportes/acumulado-egresos')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Acumulado de Egresos', 38, N'/reportes/acumulado-egresos', N'bi-bar-chart-line-fill', 65, 1, 1);
    PRINT CONCAT('Módulo Reportes/AcumuladoEgresos creado: ', SCOPE_IDENTITY());
END
GO

-- ── FASE 3b: Módulos de Clientes (si faltan) ────────────────────────────────
-- Nota: el ParentModuloId de Clientes debe coincidir con el ID raíz en tu DB.
-- Buscar ID del módulo raíz Clientes:
DECLARE @ClientesRootId INT = (SELECT TOP 1 ModuloId FROM dbo.Modulos WHERE Url = N'/clientes' AND ParentModuloId IS NULL);

IF @ClientesRootId IS NULL
BEGIN
    -- Si no existe el módulo raíz /clientes, crearlo
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Clientes', NULL, N'/clientes', N'bi-people', 35, 1, 1);
    SET @ClientesRootId = SCOPE_IDENTITY();
    PRINT CONCAT('Módulo raíz Clientes creado: ', @ClientesRootId);
END

IF @ClientesRootId IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/clientes/inquilinos')
    BEGIN
        INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
        VALUES (N'Inquilinos', @ClientesRootId, N'/clientes/inquilinos', N'bi-person-badge', 10, 1, 1);
        PRINT CONCAT('Módulo Clientes/Inquilinos creado: ', SCOPE_IDENTITY());
    END

    IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/clientes/asignaciones')
    BEGIN
        INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
        VALUES (N'Asignaciones', @ClientesRootId, N'/clientes/asignaciones', N'bi-link-45deg', 20, 1, 1);
        PRINT CONCAT('Módulo Clientes/Asignaciones creado: ', SCOPE_IDENTITY());
    END
END
GO

-- ── FASE 4: Asignar todos los módulos al SuperAdmin (RoleId=13) ──────────────

INSERT INTO dbo.RoleModulos (RoleId, ModuloId, PermiteVer, FechaAsignacion)
SELECT 13, ModuloId, 1, GETUTCDATE()
FROM dbo.Modulos
WHERE Url IN (
    -- Impuestos (6 submodulos correctos)
    '/impuestos/constantes',
    '/impuestos/periodos',
    '/impuestos/generar',
    '/impuestos/sunat',
    '/impuestos/por-periodo',
    '/impuestos/reporte',
    -- Reportes nuevos
    '/reportes/ventas',
    '/reportes/ocupacion',
    '/reportes/ganancias',
    '/reportes/detalle-ingresos',
    '/reportes/acumulado-ingresos',
    '/reportes/acumulado-egresos',
    -- Clientes (si fueron creados arriba)
    '/clientes',
    '/clientes/inquilinos',
    '/clientes/asignaciones'
)
AND Habilitado = 1
AND ModuloId NOT IN (SELECT ModuloId FROM dbo.RoleModulos WHERE RoleId = 13);

PRINT CONCAT('Módulos asignados a SuperAdmin: ', @@ROWCOUNT);
GO

-- ── FASE 5: Verificación ──────────────────────────────────────────────────────
SELECT
    m.ModuloId,
    m.Nombre,
    m.Url,
    m.ParentModuloId,
    m.Orden,
    m.Habilitado,
    CASE WHEN rm.ModuloId IS NOT NULL THEN 1 ELSE 0 END AS AsignadoSuperAdmin
FROM dbo.Modulos m
LEFT JOIN dbo.RoleModulos rm ON rm.ModuloId = m.ModuloId AND rm.RoleId = 13
WHERE m.ParentModuloId IN (38, 42)
ORDER BY m.ParentModuloId, m.Orden, m.Nombre;
GO
