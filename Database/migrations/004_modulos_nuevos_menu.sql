-- ============================================================
-- Migración 004: Registro de nuevos módulos en dbo.Modulos
-- Módulos raíz conocidos:
--   5   = Mantenimiento
--   38  = Reportes
--   42  = Impuestos
-- SuperAdmin RoleId = 13
-- Ejecutar en GaleriaDev y GaleriaQA
-- ============================================================

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

-- Helper: registrar módulo solo si no existe
-- ── Mantenimiento > Constantes (/mantenimiento/constantes) ────────────────
IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/mantenimiento/constantes')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Constantes', 5, N'/mantenimiento/constantes', N'bi-sliders', 70, 1, 1);
    PRINT CONCAT('Módulo Constantes creado: ', SCOPE_IDENTITY());
END

-- ── Mantenimiento > Series (/mantenimiento/series) ────────────────────────
IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/mantenimiento/series')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Series', 5, N'/mantenimiento/series', N'bi-123', 80, 1, 1);
    PRINT CONCAT('Módulo Series creado: ', SCOPE_IDENTITY());
END

-- ── Reportes > Movimiento de Caja ─────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/reportes/movimiento-caja')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Movimiento de Caja', 38, N'/reportes/movimiento-caja', N'bi-cash-stack', 10, 1, 1);
    PRINT CONCAT('Módulo Movimiento de Caja creado: ', SCOPE_IDENTITY());
END

-- ── Reportes > Detallado de Gastos ────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/reportes/detalle-gastos')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Detallado de Gastos', 38, N'/reportes/detalle-gastos', N'bi-receipt-cutoff', 20, 1, 1);
    PRINT CONCAT('Módulo Detalle Gastos creado: ', SCOPE_IDENTITY());
END

-- ── Reportes > Deudas de Mantenimiento ────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/reportes/deudas-mantenimiento')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Deudas de Mantenimiento', 38, N'/reportes/deudas-mantenimiento', N'bi-exclamation-triangle', 30, 1, 1);
    PRINT CONCAT('Módulo Deudas Mantenimiento creado: ', SCOPE_IDENTITY());
END

-- ── Reportes > Recibos Anulados ───────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/reportes/recibos-anulados')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Recibos Anulados', 38, N'/reportes/recibos-anulados', N'bi-x-circle', 40, 1, 1);
    PRINT CONCAT('Módulo Recibos Anulados creado: ', SCOPE_IDENTITY());
END

-- ── Reportes > Fechas de Vencimiento ──────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/reportes/fechas-vencimiento')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Fechas de Vencimiento', 38, N'/reportes/fechas-vencimiento', N'bi-calendar-event', 50, 1, 1);
    PRINT CONCAT('Módulo Fechas Vencimiento creado: ', SCOPE_IDENTITY());
END

-- ── Impuestos > Constantes ────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/constantes')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Constantes', 42, N'/impuestos/constantes', N'bi-gear-fill', 10, 1, 1);
    PRINT CONCAT('Módulo Impuestos/Constantes creado: ', SCOPE_IDENTITY());
END

-- ── Impuestos > Periodos ──────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/periodos')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Periodos', 42, N'/impuestos/periodos', N'bi-calendar3', 20, 1, 1);
    PRINT CONCAT('Módulo Impuestos/Periodos creado: ', SCOPE_IDENTITY());
END

-- ── Impuestos > Generar Impuesto ──────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/generar')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Generar Impuesto', 42, N'/impuestos/generar', N'bi-lightning-charge', 30, 1, 1);
    PRINT CONCAT('Módulo Impuestos/Generar creado: ', SCOPE_IDENTITY());
END

-- ── Impuestos > Datos SUNAT ───────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/sunat')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Datos SUNAT', 42, N'/impuestos/sunat', N'bi-bank', 40, 1, 1);
    PRINT CONCAT('Módulo Impuestos/Sunat creado: ', SCOPE_IDENTITY());
END

-- ── Impuestos > Por Periodo ───────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/por-periodo')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Consulta por Periodo', 42, N'/impuestos/por-periodo', N'bi-table', 50, 1, 1);
    PRINT CONCAT('Módulo Impuestos/PorPeriodo creado: ', SCOPE_IDENTITY());
END

-- ── Impuestos > Reporte de Impuestos ──────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/impuestos/reporte')
BEGIN
    INSERT INTO dbo.Modulos (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (N'Reporte de Impuestos', 42, N'/impuestos/reporte', N'bi-file-earmark-bar-graph', 60, 1, 1);
    PRINT CONCAT('Módulo Impuestos/Reporte creado: ', SCOPE_IDENTITY());
END
GO

-- ── Asignar todos los nuevos módulos a SuperAdmin (RoleId=13) ─────────────
INSERT INTO dbo.RoleModulos (RoleId, ModuloId, PermiteVer, FechaAsignacion)
SELECT 13, ModuloId, 1, GETUTCDATE()
FROM dbo.Modulos
WHERE Url IN (
    '/mantenimiento/constantes',
    '/mantenimiento/series',
    '/reportes/movimiento-caja',
    '/reportes/detalle-gastos',
    '/reportes/deudas-mantenimiento',
    '/reportes/recibos-anulados',
    '/reportes/fechas-vencimiento',
    '/impuestos/constantes',
    '/impuestos/periodos',
    '/impuestos/generar',
    '/impuestos/sunat',
    '/impuestos/por-periodo',
    '/impuestos/reporte'
)
AND ModuloId NOT IN (SELECT ModuloId FROM dbo.RoleModulos WHERE RoleId = 13);

PRINT CONCAT('Módulos asignados a SuperAdmin: ', @@ROWCOUNT);
GO

-- ── Verificación ──────────────────────────────────────────────────────────
SELECT ModuloId, Nombre, Url, ParentModuloId, Orden
FROM dbo.Modulos
WHERE Url IN (
    '/mantenimiento/constantes', '/mantenimiento/series',
    '/reportes/movimiento-caja', '/reportes/detalle-gastos',
    '/reportes/deudas-mantenimiento', '/reportes/recibos-anulados',
    '/reportes/fechas-vencimiento',
    '/impuestos/constantes', '/impuestos/periodos', '/impuestos/generar',
    '/impuestos/sunat', '/impuestos/por-periodo', '/impuestos/reporte'
)
ORDER BY ParentModuloId, Orden;
GO
