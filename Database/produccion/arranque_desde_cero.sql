/*
    Arranque de producción desde cero
    ------------------------------------------------------------------
    Se corre UNA VEZ sobre la base nueva de producción, restaurada de una copia de GaleriaDev
    (o de GaleriaQA). Deja la base como para empezar a operar:

      SE CONSERVA   Empresas y configuración de la galería, pisos, tiendas e inquilinos reales
                    (los de las cargas de FoxPro), catálogo de conceptos, constantes, constantes de
                    impuestos, series, factores de arbitrios, tipos de cambio, módulos y roles.
      SE VACÍA      Contratos (Padrón), cuotas, cobros y recibos (Movimiento, PagoCuota), cuenta
                    corriente, descuentos, arbitrios generados, impuestos, memorándums,
                    renovaciones, descargas de contratos, lecturas, situación actual, auditoría y
                    métricas: todo lo que se hizo en las pruebas.
      SE QUITAN     Las tiendas e inquilinos de prueba (TEST01, E2E-001, «zz», «Inquilino de
                    Prueba»...): ver las listas más abajo.
      USUARIOS      Quedan activos el administrador del sistema (@SuperAdmin) y los usuarios
                    oficiales (@Oficiales); los demás pasan a Eliminado y no pueden entrar.

    Cómo correrlo:
      1. Primero con @Aplicar = 0: hace todo dentro de una transacción, muestra lo que borraría
         y lo deshace.
      2. Si está bien, con @Aplicar = 1.
    No corre sobre GaleriaDev ni GaleriaQA.

    Después: cada usuario oficial cambia su contraseña (la de prueba es compartida); desde
    Accesos → Usuarios el administrador puede generarles una temporal.
*/

-- sqlcmd arranca con QUOTED_IDENTIFIER apagado y la tabla de usuarios tiene índices que lo
-- exigen encendido (en SSMS ya viene así).
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Aplicar    bit = 0;                           -- 0 = ensayo (ROLLBACK), 1 = aplicar
DECLARE @SuperAdmin nvarchar(256) = N'pardelentes@gmail.com';
DECLARE @Oficiales  TABLE (Email nvarchar(256) PRIMARY KEY);
INSERT INTO @Oficiales (Email) VALUES
    (N'andrea12cp@gmail.com'),
    (N'alfre1475@gmail.com'),
    (N'cleison5868@gmail.com');

-- Tiendas de prueba (códigos que no existen en el padrón de FoxPro).
DECLARE @TiendasPrueba TABLE (Codigo nvarchar(40) PRIMARY KEY);
INSERT INTO @TiendasPrueba (Codigo) VALUES
    (N'20007'), (N'20008'), (N'20009'), (N'PR-001'), (N'3002'),
    (N'TEST01'), (N'TEST-01'), (N'8009'), (N'8008'), (N'E2E-001');

DECLARE @Base sysname = DB_NAME();
IF @Base IN (N'GaleriaDev', N'GaleriaQA')
BEGIN
    RAISERROR(N'Este script es para la base nueva de producción: no se corre sobre %s.', 16, 1, @Base);
    RETURN;
END

IF NOT EXISTS (SELECT 1 FROM dbo.Usuario WHERE Email = @SuperAdmin AND Estado <> N'Eliminado')
BEGIN
    RAISERROR(N'No existe el usuario administrador %s: sin él nadie podría entrar a Accesos.', 16, 1, @SuperAdmin);
    RETURN;
END

DECLARE @Resumen TABLE (Orden int IDENTITY(1,1), Tabla nvarchar(100), Filas int, Accion nvarchar(30));

BEGIN TRANSACTION;

-- ── 1. Lo operativo: se vacía (en orden: primero las hijas) ──────────────
DELETE FROM dbo.MemorandumCarta;          INSERT INTO @Resumen VALUES (N'MemorandumCarta', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.MemorandumEmision;        INSERT INTO @Resumen VALUES (N'MemorandumEmision', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.MemorandumCorrelativo;    INSERT INTO @Resumen VALUES (N'MemorandumCorrelativo', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.ArbitrioGeneracionDetalle; INSERT INTO @Resumen VALUES (N'ArbitrioGeneracionDetalle', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.ArbitrioGeneracion;       INSERT INTO @Resumen VALUES (N'ArbitrioGeneracion', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.Arrendamiento;            INSERT INTO @Resumen VALUES (N'Arrendamiento', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.PeriodosImpuesto;         INSERT INTO @Resumen VALUES (N'PeriodosImpuesto', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.DescuentoCuota;           INSERT INTO @Resumen VALUES (N'DescuentoCuota', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.Descuento;                INSERT INTO @Resumen VALUES (N'Descuento', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.PagoCuota;                INSERT INTO @Resumen VALUES (N'PagoCuota', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.Movimiento;               INSERT INTO @Resumen VALUES (N'Movimiento', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.CtaCte;                   INSERT INTO @Resumen VALUES (N'CtaCte', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.Comprobante;              INSERT INTO @Resumen VALUES (N'Comprobante', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.PadronLectura;            INSERT INTO @Resumen VALUES (N'PadronLectura', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.SituacionActual;          INSERT INTO @Resumen VALUES (N'SituacionActual', @@ROWCOUNT, N'vaciada');
IF OBJECT_ID(N'dbo.SituacionActual_Archivo', N'U') IS NOT NULL
BEGIN
    DELETE FROM dbo.SituacionActual_Archivo; INSERT INTO @Resumen VALUES (N'SituacionActual_Archivo', @@ROWCOUNT, N'vaciada');
END
IF OBJECT_ID(N'dbo.ContratoRenovacion', N'U') IS NOT NULL
BEGIN
    DELETE FROM dbo.ContratoRenovacion;   INSERT INTO @Resumen VALUES (N'ContratoRenovacion', @@ROWCOUNT, N'vaciada');
END
DELETE FROM dbo.ContratoDescarga;         INSERT INTO @Resumen VALUES (N'ContratoDescarga', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.Padron;                   INSERT INTO @Resumen VALUES (N'Padron (contratos)', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.AuditoriaSeguridad;       INSERT INTO @Resumen VALUES (N'AuditoriaSeguridad', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.SistemaMetricaBaseDatos;  INSERT INTO @Resumen VALUES (N'SistemaMetricaBaseDatos', @@ROWCOUNT, N'vaciada');

-- ── 2. Tiendas: se quedan las reales; salen las de prueba ────────────────
-- Los propietarios y los documentos adjuntos que hay son de prueba (los archivos, además, no
-- viajan con la base).
DELETE FROM dbo.TiendaDocumento;          INSERT INTO @Resumen VALUES (N'TiendaDocumento', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.TiendaPropietarios;       INSERT INTO @Resumen VALUES (N'TiendaPropietarios', @@ROWCOUNT, N'vaciada');
DELETE t FROM dbo.Tienda t
WHERE (t.EmpresaId = 3 AND LTRIM(RTRIM(t.Codigo)) IN (SELECT Codigo FROM @TiendasPrueba))
   OR LTRIM(RTRIM(t.Codigo)) IN (N'TEST01', N'TEST-01', N'E2E-001');
INSERT INTO @Resumen VALUES (N'Tienda (de prueba)', @@ROWCOUNT, N'borradas');

-- ── 3. Inquilinos: se quedan las cargas de FoxPro (26/06 y 12/08/2026) ───
-- El resto se creó a mano en las pruebas: «Inquilino de Prueba S.A.C.», «EMPRESA TEST GALEIA»,
-- «Juan Prueba Perez», «Josue Test», «zz»...
DELETE i FROM dbo.Inquilino i
WHERE i.EmpresaId = 3
  AND CONVERT(date, i.FechaCreacion) NOT IN ('2026-06-26', '2026-08-12');
INSERT INTO @Resumen VALUES (N'Inquilino (de prueba)', @@ROWCOUNT, N'borrados');

-- ── 4. Usuarios: el administrador y los oficiales ────────────────────────
-- Los demás no entran: Eliminado, sin marcas de administrador y con una clave que no sirve.
-- El usuario protegido de pruebas (juan@ejemplo.com) no se puede desproteger con un UPDATE:
-- TR_Usuario_ProtectSuperAdmin lo impide siempre. Para traspasar la protección al administrador
-- real se apaga el trigger dentro de esta transacción y se vuelve a encender al final; si algo
-- falla, la reversión lo deja encendido. Primero la baja: solo puede haber un SuperAdmin activo
-- (UX_Usuario_ActiveSuperAdmin_Unique).
DISABLE TRIGGER dbo.TR_Usuario_ProtectSuperAdmin ON dbo.Usuario;

UPDATE u
SET Estado = N'Eliminado',
    IsSuperAdmin = 0,
    IsProtectedSystemUser = 0,
    PasswordHash = CRYPT_GEN_RANDOM(64),
    TokenRestablecer = NULL,
    TokenExpiracion = NULL,
    FechaModificacion = SYSUTCDATETIME()
FROM dbo.Usuario u
WHERE u.Email <> @SuperAdmin
  AND u.Email NOT IN (SELECT Email FROM @Oficiales)
  AND (u.Estado <> N'Eliminado' OR u.IsSuperAdmin = 1 OR u.IsProtectedSystemUser = 1);
INSERT INTO @Resumen VALUES (N'Usuario (fuera: pasan a Eliminado)', @@ROWCOUNT, N'desactivados');

UPDATE dbo.Usuario
SET IsSuperAdmin = 1, IsProtectedSystemUser = 1, Estado = N'Activo', FechaModificacion = SYSUTCDATETIME()
WHERE Email = @SuperAdmin;

IF NOT EXISTS (SELECT 1 FROM dbo.UsuarioRoles ur JOIN dbo.Roles r ON r.RoleId = ur.RolId
               JOIN dbo.Usuario u ON u.UsuarioId = ur.UsuarioId
               WHERE u.Email = @SuperAdmin AND r.Name = N'SuperAdmin')
    INSERT INTO dbo.UsuarioRoles (UsuarioId, RolId, FechaCreacion, AsignadoEn)
    SELECT u.UsuarioId, r.RoleId, SYSUTCDATETIME(), SYSUTCDATETIME()
    FROM dbo.Usuario u CROSS JOIN dbo.Roles r
    WHERE u.Email = @SuperAdmin AND r.Name = N'SuperAdmin';

ENABLE TRIGGER dbo.TR_Usuario_ProtectSuperAdmin ON dbo.Usuario;

-- Lo que el trigger cuida: un SuperAdmin activo y protegido, el administrador real.
IF (SELECT COUNT(*) FROM dbo.Usuario WHERE IsSuperAdmin = 1 AND Estado = N'Activo') <> 1
   OR NOT EXISTS (SELECT 1 FROM dbo.Usuario WHERE Email = @SuperAdmin AND IsSuperAdmin = 1
                  AND IsProtectedSystemUser = 1 AND Estado = N'Activo')
BEGIN
    ROLLBACK TRANSACTION;
    RAISERROR(N'El traspaso del administrador no quedó bien: no se cambió nada.', 16, 1);
    RETURN;
END

-- ── Resultado ────────────────────────────────────────────────────────────
SELECT Tabla, Filas, Accion FROM @Resumen ORDER BY Orden;

SELECT N'Quedan' AS Que,
       (SELECT COUNT(*) FROM dbo.Tienda WHERE EmpresaId = 3)    AS Tiendas,
       (SELECT COUNT(*) FROM dbo.Inquilino WHERE EmpresaId = 3) AS Inquilinos,
       (SELECT COUNT(*) FROM dbo.Piso WHERE EmpresaId = 3)      AS Pisos,
       (SELECT COUNT(*) FROM dbo.ConceptoEgreso WHERE EmpresaId = 3) AS Conceptos,
       (SELECT COUNT(*) FROM dbo.Padron)                        AS Contratos,
       (SELECT COUNT(*) FROM dbo.Movimiento)                    AS Movimientos;

SELECT u.Email, u.Estado, u.IsSuperAdmin,
       STRING_AGG(r.Name, N', ') AS Roles
FROM dbo.Usuario u
LEFT JOIN dbo.UsuarioRoles ur ON ur.UsuarioId = u.UsuarioId
LEFT JOIN dbo.Roles r ON r.RoleId = ur.RolId
WHERE u.Estado <> N'Eliminado'
GROUP BY u.Email, u.Estado, u.IsSuperAdmin
ORDER BY u.IsSuperAdmin DESC, u.Email;

IF @Aplicar = 1
BEGIN
    COMMIT TRANSACTION;
    PRINT N'Aplicado. La base quedó lista para empezar desde cero.';
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    PRINT N'Ensayo: no se cambió nada. Revisa el resultado y vuelve a correrlo con @Aplicar = 1.';
END
