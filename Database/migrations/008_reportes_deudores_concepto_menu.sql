-- ============================================================
-- Migración 008: Módulos de Reportes faltantes del gap analysis FoxPro
--   - Lista de Deudores  (/reportes/deudores)
--   - Reporte Por Concepto (/reportes/por-concepto)
-- Módulos raíz:
--   38 = Reportes
-- SuperAdmin RoleId = 13
-- Ejecutar en GaleriaDev y GaleriaQA
-- ============================================================

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

-- ── Insertar módulo Deudores si no existe ─────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/reportes/deudores')
BEGIN
    INSERT INTO dbo.Modulos
        (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES
        (N'Lista de Deudores', 38, N'/reportes/deudores',
         N'bi bi-people-fill', 20, 1, 1);

    PRINT CONCAT('Módulo /reportes/deudores creado con Id=', SCOPE_IDENTITY());
END
ELSE
BEGIN
    UPDATE dbo.Modulos SET Habilitado = 1
    WHERE Url = N'/reportes/deudores';
    PRINT 'Módulo /reportes/deudores ya existía — habilitado.';
END
GO

-- ── Insertar módulo Por Concepto si no existe ─────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE Url = N'/reportes/por-concepto')
BEGIN
    INSERT INTO dbo.Modulos
        (Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES
        (N'Reporte por Concepto', 38, N'/reportes/por-concepto',
         N'bi bi-pie-chart-fill', 21, 1, 1);

    PRINT CONCAT('Módulo /reportes/por-concepto creado con Id=', SCOPE_IDENTITY());
END
ELSE
BEGIN
    UPDATE dbo.Modulos SET Habilitado = 1
    WHERE Url = N'/reportes/por-concepto';
    PRINT 'Módulo /reportes/por-concepto ya existía — habilitado.';
END
GO

-- ── Asignar ambos módulos al SuperAdmin (RoleId=13) ──────────────────────────
DECLARE @ModDeudores   INT = (SELECT ModuloId FROM dbo.Modulos WHERE Url = N'/reportes/deudores');
DECLARE @ModConcepto   INT = (SELECT ModuloId FROM dbo.Modulos WHERE Url = N'/reportes/por-concepto');

IF @ModDeudores IS NOT NULL AND NOT EXISTS (
    SELECT 1 FROM dbo.RoleModulos WHERE RoleId = 13 AND ModuloId = @ModDeudores)
BEGIN
    INSERT INTO dbo.RoleModulos (RoleId, ModuloId, PermiteVer, FechaAsignacion)
    VALUES (13, @ModDeudores, 1, GETDATE());
    PRINT 'RoleModulos asignado: SuperAdmin → Deudores';
END

IF @ModConcepto IS NOT NULL AND NOT EXISTS (
    SELECT 1 FROM dbo.RoleModulos WHERE RoleId = 13 AND ModuloId = @ModConcepto)
BEGIN
    INSERT INTO dbo.RoleModulos (RoleId, ModuloId, PermiteVer, FechaAsignacion)
    VALUES (13, @ModConcepto, 1, GETDATE());
    PRINT 'RoleModulos asignado: SuperAdmin → Por Concepto';
END
GO

-- ── Verificación ─────────────────────────────────────────────────────────────
SELECT m.ModuloId, m.Nombre, m.Url, m.Habilitado,
       rm.RoleId, rm.PermiteVer
FROM   dbo.Modulos m
LEFT JOIN dbo.RoleModulos rm ON rm.ModuloId = m.ModuloId AND rm.RoleId = 13
WHERE  m.Url IN (N'/reportes/deudores', N'/reportes/por-concepto');
GO
