-- ============================================================================
-- 020_roles_operativos.sql
--
-- Deja los cinco roles con los que opera la galeria y reparte los modulos:
--
--   SuperAdmin              todo, incluida la configuracion del sistema y Accesos.
--   Administrador de Galeria  todo lo de la galeria, sin tocar configuracion del sistema.
--   Cobranzas               cobros, padron de tiendas y los reportes de caja.
--   Contabilidad            impuestos, gastos y reportes.
--   Lector                  ve lo mismo que Administrador de Galeria, pero no edita.
--
-- Es idempotente: crea lo que falta y no pisa una matriz que se haya ajustado
-- despues a mano desde la pantalla de Accesos.
-- ============================================================================

SET NOCOUNT ON;

-- ── 1. Marca de solo lectura en el rol ──────────────────────────────────────
IF COL_LENGTH('dbo.Roles', 'SoloLectura') IS NULL
BEGIN
    ALTER TABLE dbo.Roles ADD SoloLectura BIT NOT NULL CONSTRAINT DF_Roles_SoloLectura DEFAULT (0);
    PRINT 'Roles.SoloLectura agregada.';
END
GO

-- ── 2. Marca de rol de sistema (no se puede borrar desde la pantalla) ───────
IF COL_LENGTH('dbo.Roles', 'IsSystemRole') IS NULL
BEGIN
    ALTER TABLE dbo.Roles ADD IsSystemRole BIT NOT NULL CONSTRAINT DF_Roles_IsSystemRole DEFAULT (0);
    PRINT 'Roles.IsSystemRole agregada.';
END
GO

-- ── 3. Los roles que faltan ─────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM dbo.Roles WHERE Name = 'Cobranzas')
    INSERT INTO dbo.Roles (Name, Description)
    VALUES ('Cobranzas', 'Cobros, padron de tiendas y reportes de caja.');

IF NOT EXISTS (SELECT 1 FROM dbo.Roles WHERE Name = 'Contabilidad')
    INSERT INTO dbo.Roles (Name, Description)
    VALUES ('Contabilidad', 'Impuestos, gastos y reportes.');

IF NOT EXISTS (SELECT 1 FROM dbo.Roles WHERE Name = 'AdminGaleria')
    INSERT INTO dbo.Roles (Name, Description)
    VALUES ('AdminGaleria', 'Toda la operacion de sus galerias, sin configuracion del sistema.');

IF NOT EXISTS (SELECT 1 FROM dbo.Roles WHERE Name = 'Lector')
    INSERT INTO dbo.Roles (Name, Description)
    VALUES ('Lector', 'Consulta y exportacion. No edita ni agrega.');
GO

-- El SuperAdmin no se puede borrar ni renombrar desde la pantalla de Accesos.
UPDATE dbo.Roles SET IsSystemRole = 1 WHERE Name = 'SuperAdmin';

-- El Lector nunca escribe: lo aplica el backend, no solo la interfaz.
UPDATE dbo.Roles SET SoloLectura = 1 WHERE Name = 'Lector';
UPDATE dbo.Roles SET SoloLectura = 0 WHERE Name IN ('SuperAdmin', 'AdminGaleria', 'Cobranzas', 'Contabilidad');
GO

-- ── 4. Matriz de modulos ────────────────────────────────────────────────────
-- Solo se rellena la matriz de un rol que aun no tenga ninguna: si alguien la
-- ajusto desde la pantalla, este script no la toca.

DECLARE @Sistema TABLE (ModuloId INT PRIMARY KEY);
-- Configuracion del sistema: fuera del alcance de todos menos SuperAdmin.
INSERT INTO @Sistema (ModuloId) VALUES
    (15),   -- Claves de Acceso
    (11),   -- Administracion
    (12),   -- Roles
    (16),   -- Constantes
    (21),   -- Series
    (14),   -- Plan de Cuentas
    (17),   -- Eliminacion de Recibos Generados
    (45),   -- Formato
    (46),   -- Formato de Recibos
    (47),   -- Formato de Reportes
    (4018); -- Constantes de Impuestos

DECLARE @Cobranzas TABLE (ModuloId INT PRIMARY KEY);
INSERT INTO @Cobranzas (ModuloId) VALUES
    (5), (13),                       -- Mantenimiento > Padron de Tiendas (Ver Padron y sus cobros)
    (24), (30), (36), (33), (34), (35),  -- Comprobantes: cobranzas, consulta, cta cte, anulacion, recibos mant.
    (38), (3013), (4026), (4013), (4017); -- Reportes de caja y deudores

DECLARE @Contabilidad TABLE (ModuloId INT PRIMARY KEY);
INSERT INTO @Contabilidad (ModuloId) VALUES
    (42), (4020), (4022), (4023), (4021), (4019),   -- Impuestos (sin Constantes)
    (24), (32), (31), (29),                          -- Gastos, egreso de caja, gastos de mantenimiento
    (19),                                            -- Tipo de Cambio
    (38), (4013), (4017), (39), (41), (3013), (4015),
    (4014), (40), (4016), (4026), (4027), (4024), (4025);

-- Reemplaza la matriz de un rol solo si esta vacia.
DECLARE @RolId INT, @Nombre NVARCHAR(100);

DECLARE cur CURSOR LOCAL FAST_FORWARD FOR
    SELECT RoleId, Name FROM dbo.Roles
    WHERE Name IN ('SuperAdmin', 'AdminGaleria', 'Cobranzas', 'Contabilidad', 'Lector');

OPEN cur;
FETCH NEXT FROM cur INTO @RolId, @Nombre;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.RoleModulos WHERE RoleId = @RolId)
    BEGIN
        INSERT INTO dbo.RoleModulos (RoleId, ModuloId, PermiteVer, FechaAsignacion)
        SELECT @RolId, m.ModuloId, 1, SYSUTCDATETIME()
        FROM dbo.Modulos m
        WHERE
            (@Nombre = 'SuperAdmin')
         OR (@Nombre IN ('AdminGaleria', 'Lector')
             AND m.ModuloId NOT IN (SELECT ModuloId FROM @Sistema))
         OR (@Nombre = 'Cobranzas'
             AND m.ModuloId IN (SELECT ModuloId FROM @Cobranzas))
         OR (@Nombre = 'Contabilidad'
             AND m.ModuloId IN (SELECT ModuloId FROM @Contabilidad));

        PRINT CONCAT('Matriz inicial de ', @Nombre, ': ', @@ROWCOUNT, ' modulo(s).');
    END
    ELSE
        PRINT CONCAT('Rol ', @Nombre, ' ya tenia matriz; no se toca.');

    FETCH NEXT FROM cur INTO @RolId, @Nombre;
END
CLOSE cur;
DEALLOCATE cur;
GO
