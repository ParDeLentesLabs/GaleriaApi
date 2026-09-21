/*
    030 — Roles ajustados a los niveles de FoxPro
    ------------------------------------------------------------------
    FoxPro tenía dos niveles de usuario (ingreso.scx):
      - Nivel 1: el menú completo (menu4.mpr).
      - Nivel 2, el operador (menu444.mpr): Padrón; Energía (solo la lectura manual), Cobranzas,
        Egreso de Caja, Gastos, Cta. Cte., Detallado de Ingresos, Recibo de Mantenimiento y
        Fechas de Vencimiento. Sin Anulación, sin Control de Cobranza, sin Reportes ni Impuestos.

    En la web el rol Cobranzas hace de operador, pero podía anular recibos (en FoxPro solo el
    nivel 1) y no tenía Egreso de Caja, Gastos ni la carga de lecturas. Queda así:

      Cobranzas     = el nivel 2 de FoxPro:
                      5 Mantenimiento · 13 Padrón de Tiendas · 18 Lectura de luz (lectura manual)
                      24 Comprobantes · 30 Cobranzas · 31 Egreso Caja · 32 Gastos · 33 Cta. Cte.
                      35 Recibos de Mantenimiento
                      38 Reportes · 3013 Detalle de Ingresos · 4017 Fechas de Vencimiento
                      (sale 34 Anulación de Recibos, 36 Consulta/Control de Cobranzas,
                       4013 Movimiento de Caja y 4026 Lista de Deudores)
      AdminGaleria  = el nivel 1 sin la configuración del sistema: suma 17 Eliminación de Recibos
                      Generados, que en FoxPro usaba el nivel 1 para corregir lo generado por error.
      Lector        = lo mismo que ve AdminGaleria, sin escribir: también suma 17.
      SuperAdmin no cambia. Contabilidad conserva sus módulos.

    Además, el menú se arma desde las raíces (AuthService.ConstruirMenuJerarquico): un módulo
    cuyo padre no está asignado no aparece. Contabilidad tenía Tipo de Cambio (19) sin
    Mantenimiento (5) y no lo veía; el último paso asigna el padre que falte en cualquier rol.

    Los módulos viajan en el token: cada usuario ve el cambio al volver a iniciar sesión.
    Idempotente. Mismo reparto que RolesSeeder.cs (para bases nuevas).
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

BEGIN TRANSACTION;

DECLARE @Cobranzas int = (SELECT RoleId FROM dbo.Roles WHERE Name = 'Cobranzas');
DECLARE @Admin     int = (SELECT RoleId FROM dbo.Roles WHERE Name = 'AdminGaleria');
DECLARE @Lector    int = (SELECT RoleId FROM dbo.Roles WHERE Name = 'Lector');

-- ── Cobranzas: exactamente el menú del nivel 2 ───────────────────────────
IF @Cobranzas IS NOT NULL
BEGIN
    DECLARE @Operador TABLE (ModuloId int PRIMARY KEY);
    INSERT INTO @Operador (ModuloId)
    SELECT m.ModuloId FROM dbo.Modulos m
    WHERE m.ModuloId IN (5, 13, 18, 24, 30, 31, 32, 33, 35, 38, 3013, 4017);

    DELETE rm FROM dbo.RoleModulos rm
    WHERE rm.RoleId = @Cobranzas
      AND rm.ModuloId NOT IN (SELECT ModuloId FROM @Operador);

    UPDATE rm SET PermiteVer = 1
    FROM dbo.RoleModulos rm
    WHERE rm.RoleId = @Cobranzas AND rm.ModuloId IN (SELECT ModuloId FROM @Operador) AND rm.PermiteVer = 0;

    INSERT INTO dbo.RoleModulos (RoleId, ModuloId, PermiteVer, FechaAsignacion)
    SELECT @Cobranzas, o.ModuloId, 1, SYSUTCDATETIME()
    FROM @Operador o
    WHERE NOT EXISTS (SELECT 1 FROM dbo.RoleModulos rm WHERE rm.RoleId = @Cobranzas AND rm.ModuloId = o.ModuloId);

    UPDATE dbo.Roles
    SET Description = 'Operador, como el nivel 2 de FoxPro: cobros, egresos y gastos de caja, padron, cta. cte. y lecturas de luz. No anula recibos.'
    WHERE RoleId = @Cobranzas;
END

-- ── AdminGaleria y Lector: Eliminación de Recibos Generados ──────────────
INSERT INTO dbo.RoleModulos (RoleId, ModuloId, PermiteVer, FechaAsignacion)
SELECT r.RoleId, 17, 1, SYSUTCDATETIME()
FROM (VALUES (@Admin), (@Lector)) AS r(RoleId)
WHERE r.RoleId IS NOT NULL
  AND EXISTS (SELECT 1 FROM dbo.Modulos WHERE ModuloId = 17)
  AND NOT EXISTS (SELECT 1 FROM dbo.RoleModulos rm WHERE rm.RoleId = r.RoleId AND rm.ModuloId = 17);

UPDATE rm SET PermiteVer = 1
FROM dbo.RoleModulos rm
WHERE rm.ModuloId = 17 AND rm.RoleId IN (@Admin, @Lector) AND rm.PermiteVer = 0;

-- ── Menús padre que falten (un hijo sin su padre no se ve) ───────────────
DECLARE @Agregados int = 1;
WHILE @Agregados > 0
BEGIN
    INSERT INTO dbo.RoleModulos (RoleId, ModuloId, PermiteVer, FechaAsignacion)
    SELECT DISTINCT rm.RoleId, m.ParentModuloId, 1, SYSUTCDATETIME()
    FROM dbo.RoleModulos rm
    JOIN dbo.Modulos m ON m.ModuloId = rm.ModuloId
    JOIN dbo.Roles r ON r.RoleId = rm.RoleId AND r.Activo = 1
    WHERE rm.PermiteVer = 1
      AND m.ParentModuloId IS NOT NULL
      AND NOT EXISTS (SELECT 1 FROM dbo.RoleModulos p
                      WHERE p.RoleId = rm.RoleId AND p.ModuloId = m.ParentModuloId);
    SET @Agregados = @@ROWCOUNT;

    UPDATE p SET PermiteVer = 1
    FROM dbo.RoleModulos p
    JOIN dbo.Roles r ON r.RoleId = p.RoleId AND r.Activo = 1
    WHERE p.PermiteVer = 0
      AND EXISTS (SELECT 1 FROM dbo.RoleModulos rm
                  JOIN dbo.Modulos m ON m.ModuloId = rm.ModuloId
                  WHERE rm.RoleId = p.RoleId AND rm.PermiteVer = 1 AND m.ParentModuloId = p.ModuloId);
    SET @Agregados = @Agregados + @@ROWCOUNT;
END

COMMIT TRANSACTION;
GO
