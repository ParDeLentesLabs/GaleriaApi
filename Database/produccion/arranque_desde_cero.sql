/*
    Arranque de producción desde cero
    ------------------------------------------------------------------
    Se corre UNA VEZ sobre la base nueva de producción (GaleriaProd), restaurada de una copia de
    GaleriaQA (o de GaleriaDev). Deja la base vacía de operación, para empezar a cargar desde cero:

      SE CONSERVA   La configuración: la galería y su configuración (datos del recibo), pisos, tipos
                    de sótano, catálogo de conceptos, constantes, constantes de impuestos, series de
                    recibo, factores de arbitrios y de agua, tipo de cambio de SUNAT, plantilla del
                    contrato, módulos, roles y permisos.
      SE VACÍA      Tiendas (con sus propietarios y documentos) e inquilinos: producción empieza sin
                    ninguno (decisión del 14/11/2026). También contratos (Padrón) y todo lo que cuelga
                    de ellos (renovaciones, ampliaciones, anulaciones, contratos firmados, versión de
                    plantilla de cada uno), cuotas, cobros y recibos (Movimiento, PagoCuota, anulaciones
                    de recibos), cuenta corriente, descuentos, arbitrios generados, impuestos,
                    memorándums, descargas, lecturas, situación actual, tipo de cambio del día cargado
                    en las pruebas, sesiones, avisos, auditoría y métricas.
      GALERÍAS      Quedan activas solo las de @GaleriasActivas (las demás eran de demostración) y
                    sin foto (los archivos no viajan con la base). Si se pasan, @DireccionGaleria y
                    @TelefonoGaleria reemplazan los de la galería 3: la dirección sale en los
                    contratos como la del arrendador.
      USUARIOS      @SuperAdmin queda como el SuperAdmin protegido (la marca que no se puede quitar
                    ni eliminar); @OtrosSuperAdmin, SuperAdmin por rol; @AdminsGaleria, solo con el rol
                    AdminGaleria. Todos activos y desbloqueados; los demás pasan a Eliminado y no
                    pueden entrar. Con @InvalidarClavesAdmins = 1 la clave de prueba de los
                    AdminGaleria deja de servir: un SuperAdmin les genera una temporal en
                    Accesos → Usuarios.

    Cómo correrlo (lo hace Infra/produccion/pase.sh, paso «arranque»):
      1. Primero «ensayo» (@Aplicar = 0): hace todo dentro de una transacción, muestra lo que
         borraría y lo deshace.
      2. Si está bien, «aplicar» (@Aplicar = 1).
    No corre sobre GaleriaDev ni GaleriaQA.
*/

-- sqlcmd arranca con QUOTED_IDENTIFIER apagado y la tabla de usuarios tiene índices que lo
-- exigen encendido (en SSMS ya viene así).
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

-- ── Parámetros (pase.sh reemplaza las líneas marcadas con «-- @param») ─────────────────
DECLARE @Aplicar    bit = 0;                                   -- @param 0 = ensayo (ROLLBACK), 1 = aplicar
DECLARE @SuperAdmin nvarchar(256) = N'pardelentes@gmail.com';  -- @param
DECLARE @InvalidarClavesAdmins bit = 1;                        -- @param
DECLARE @DireccionGaleria nvarchar(250) = NULL;                -- @param NULL = no cambia
DECLARE @TelefonoGaleria  nvarchar(40)  = NULL;                -- @param NULL = no cambia
DECLARE @OtrosSuperAdmin TABLE (Email nvarchar(256) PRIMARY KEY);
INSERT INTO @OtrosSuperAdmin (Email) VALUES                    -- @param
    (N'ollaraya@gmail.com');
DECLARE @AdminsGaleria TABLE (Email nvarchar(256) PRIMARY KEY);
INSERT INTO @AdminsGaleria (Email) VALUES                      -- @param
    (N'andrea12cp@gmail.com'),
    (N'alfre1475@gmail.com'),
    (N'cleison5868@gmail.com');
DECLARE @GaleriasActivas TABLE (EmpresaId int PRIMARY KEY);
INSERT INTO @GaleriasActivas (EmpresaId) VALUES (3);           -- @param Galería Exportadores

DECLARE @Base sysname = DB_NAME();
IF @Base IN (N'GaleriaDev', N'GaleriaQA', N'master', N'msdb', N'model', N'tempdb')
BEGIN
    RAISERROR(N'Este script es para la base nueva de producción: no se corre sobre %s.', 16, 1, @Base);
    RETURN;
END

IF NOT EXISTS (SELECT 1 FROM dbo.Usuario WHERE Email = @SuperAdmin AND Estado <> N'Eliminado')
BEGIN
    RAISERROR(N'No existe el usuario administrador %s: sin él nadie podría entrar a Accesos.', 16, 1, @SuperAdmin);
    RETURN;
END

IF EXISTS (SELECT 1 FROM @OtrosSuperAdmin o JOIN @AdminsGaleria a ON a.Email = o.Email)
   OR EXISTS (SELECT 1 FROM @OtrosSuperAdmin WHERE Email = @SuperAdmin)
   OR EXISTS (SELECT 1 FROM @AdminsGaleria WHERE Email = @SuperAdmin)
BEGIN
    RAISERROR(N'Un mismo correo figura en dos listas de usuarios (SuperAdmin y AdminGaleria).', 16, 1);
    RETURN;
END

IF 1 + (SELECT COUNT(*) FROM @OtrosSuperAdmin) > 3
BEGIN
    RAISERROR(N'Como mucho 3 SuperAdmin (la API no deja más).', 16, 1);
    RETURN;
END

IF NOT EXISTS (SELECT 1 FROM dbo.Empresa e JOIN @GaleriasActivas g ON g.EmpresaId = e.EmpresaId)
BEGIN
    RAISERROR(N'Ninguna de @GaleriasActivas existe en la base.', 16, 1);
    RETURN;
END

DECLARE @RolSuperAdmin int = (SELECT RoleId FROM dbo.Roles WHERE Name = N'SuperAdmin');
DECLARE @RolAdminGaleria int = (SELECT RoleId FROM dbo.Roles WHERE Name = N'AdminGaleria');
IF @RolSuperAdmin IS NULL OR @RolAdminGaleria IS NULL
BEGIN
    RAISERROR(N'Faltan los roles SuperAdmin o AdminGaleria en dbo.Roles.', 16, 1);
    RETURN;
END

DECLARE @Resumen TABLE (Orden int IDENTITY(1,1), Tabla nvarchar(100), Filas int, Accion nvarchar(30));
DECLARE @n int;

BEGIN TRANSACTION;

-- ── 1. Lo operativo: se vacía (en orden: primero las hijas) ──────────────
-- Las tablas que agregaron las migraciones 033 a 041 van con IF OBJECT_ID: una copia anterior podría no tenerlas.
IF OBJECT_ID(N'dbo.ContratoPlantilla', N'U') IS NOT NULL
BEGIN DELETE FROM dbo.ContratoPlantilla;  INSERT INTO @Resumen VALUES (N'ContratoPlantilla', @@ROWCOUNT, N'vaciada'); END
IF OBJECT_ID(N'dbo.ContratoArchivo', N'U') IS NOT NULL
BEGIN DELETE FROM dbo.ContratoArchivo;    INSERT INTO @Resumen VALUES (N'ContratoArchivo (firmados)', @@ROWCOUNT, N'vaciada'); END
IF OBJECT_ID(N'dbo.ContratoAnulacion', N'U') IS NOT NULL
BEGIN DELETE FROM dbo.ContratoAnulacion;  INSERT INTO @Resumen VALUES (N'ContratoAnulacion', @@ROWCOUNT, N'vaciada'); END
IF OBJECT_ID(N'dbo.ContratoAmpliacion', N'U') IS NOT NULL
BEGIN DELETE FROM dbo.ContratoAmpliacion; INSERT INTO @Resumen VALUES (N'ContratoAmpliacion', @@ROWCOUNT, N'vaciada'); END
IF OBJECT_ID(N'dbo.ReciboAnulacion', N'U') IS NOT NULL
BEGIN DELETE FROM dbo.ReciboAnulacion;    INSERT INTO @Resumen VALUES (N'ReciboAnulacion', @@ROWCOUNT, N'vaciada'); END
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
BEGIN DELETE FROM dbo.SituacionActual_Archivo; INSERT INTO @Resumen VALUES (N'SituacionActual_Archivo', @@ROWCOUNT, N'vaciada'); END
IF OBJECT_ID(N'dbo.ContratoRenovacion', N'U') IS NOT NULL
BEGIN DELETE FROM dbo.ContratoRenovacion; INSERT INTO @Resumen VALUES (N'ContratoRenovacion', @@ROWCOUNT, N'vaciada'); END
DELETE FROM dbo.ContratoDescarga;         INSERT INTO @Resumen VALUES (N'ContratoDescarga', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.Padron;                   INSERT INTO @Resumen VALUES (N'Padron (contratos)', @@ROWCOUNT, N'vaciada');
-- El tipo de cambio del día lo carga la oficina cada día: lo de las pruebas no vale (el de SUNAT sí queda).
IF OBJECT_ID(N'dbo.TipoCambioDia', N'U') IS NOT NULL
BEGIN DELETE FROM dbo.TipoCambioDia;      INSERT INTO @Resumen VALUES (N'TipoCambioDia (pruebas)', @@ROWCOUNT, N'vaciada'); END
IF OBJECT_ID(N'dbo.SesionUsuario', N'U') IS NOT NULL
BEGIN DELETE FROM dbo.SesionUsuario;      INSERT INTO @Resumen VALUES (N'SesionUsuario', @@ROWCOUNT, N'vaciada'); END
IF OBJECT_ID(N'dbo.AvisoSeguridad', N'U') IS NOT NULL
BEGIN DELETE FROM dbo.AvisoSeguridad;     INSERT INTO @Resumen VALUES (N'AvisoSeguridad', @@ROWCOUNT, N'vaciada'); END
DELETE FROM dbo.AuditoriaSeguridad;       INSERT INTO @Resumen VALUES (N'AuditoriaSeguridad', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.SistemaMetricaBaseDatos;  INSERT INTO @Resumen VALUES (N'SistemaMetricaBaseDatos', @@ROWCOUNT, N'vaciada');

-- ── 2. Tiendas e inquilinos: producción empieza sin ninguno ──────────────
DELETE FROM dbo.TiendaDocumento;          INSERT INTO @Resumen VALUES (N'TiendaDocumento', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.TiendaPropietarios;       INSERT INTO @Resumen VALUES (N'TiendaPropietarios', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.Tienda;                   INSERT INTO @Resumen VALUES (N'Tienda', @@ROWCOUNT, N'vaciada');
DELETE FROM dbo.Inquilino;                INSERT INTO @Resumen VALUES (N'Inquilino', @@ROWCOUNT, N'vaciada');

-- ── 3. Galerías ───────────────────────────────────────────────────────────
-- Las de demostración (Galeria Mall, Plaza Norte...) quedan inactivas: nadie las ve al elegir galería.
-- La foto subida en QA no viaja (el archivo está en la carpeta de QA): todas vuelven a la genérica.
UPDATE dbo.Empresa SET Activo = 0, FechaModificacion = SYSUTCDATETIME()
WHERE Activo = 1 AND EmpresaId NOT IN (SELECT EmpresaId FROM @GaleriasActivas);
INSERT INTO @Resumen VALUES (N'Empresa (demostración: inactivas)', @@ROWCOUNT, N'desactivadas');
UPDATE dbo.Empresa SET Logo = NULL WHERE Logo IS NOT NULL;
INSERT INTO @Resumen VALUES (N'Empresa (foto: genérica)', @@ROWCOUNT, N'sin foto');
IF @DireccionGaleria IS NOT NULL OR @TelefonoGaleria IS NOT NULL
BEGIN
    UPDATE dbo.Empresa
    SET Direccion = COALESCE(@DireccionGaleria, Direccion),
        Telefono  = COALESCE(@TelefonoGaleria, Telefono),
        FechaModificacion = SYSUTCDATETIME()
    WHERE EmpresaId = 3;
    INSERT INTO @Resumen VALUES (N'Empresa 3 (dirección / teléfono)', @@ROWCOUNT, N'actualizada');
END;  -- DISABLE TRIGGER exige que la sentencia anterior termine en «;»

-- ── 4. Usuarios: dos SuperAdmin y los AdminGaleria ───────────────────────
-- Los demás no entran: Eliminado, sin marcas de administrador y con una clave que no sirve.
-- El usuario protegido de pruebas (juan@ejemplo.com) no se puede desproteger con un UPDATE:
-- TR_Usuario_ProtectSuperAdmin lo impide siempre. Para traspasar la protección a @SuperAdmin se
-- apaga el trigger dentro de esta transacción y se vuelve a encender al final; si algo falla, la
-- reversión lo deja encendido. Primero la baja: solo puede haber una marca IsSuperAdmin activa
-- (UX_Usuario_ActiveSuperAdmin_Unique). Los demás SuperAdmin lo son por rol (la API acepta la
-- marca o el rol).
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
  AND u.Email NOT IN (SELECT Email FROM @OtrosSuperAdmin)
  AND u.Email NOT IN (SELECT Email FROM @AdminsGaleria)
  AND (u.Estado <> N'Eliminado' OR u.IsSuperAdmin = 1 OR u.IsProtectedSystemUser = 1);
INSERT INTO @Resumen VALUES (N'Usuario (fuera: pasan a Eliminado)', @@ROWCOUNT, N'desactivados');

-- Los que quedan sin la marca (por si alguno la tenía) antes de dársela a @SuperAdmin.
UPDATE dbo.Usuario SET IsSuperAdmin = 0, IsProtectedSystemUser = 0, FechaModificacion = SYSUTCDATETIME()
WHERE (Email IN (SELECT Email FROM @OtrosSuperAdmin) OR Email IN (SELECT Email FROM @AdminsGaleria))
  AND (IsSuperAdmin = 1 OR IsProtectedSystemUser = 1);

UPDATE dbo.Usuario
SET IsSuperAdmin = 1, IsProtectedSystemUser = 1, Estado = N'Activo', FechaModificacion = SYSUTCDATETIME()
WHERE Email = @SuperAdmin;

ENABLE TRIGGER dbo.TR_Usuario_ProtectSuperAdmin ON dbo.Usuario;

UPDATE dbo.Usuario SET Estado = N'Activo', FechaModificacion = SYSUTCDATETIME()
WHERE (Email IN (SELECT Email FROM @OtrosSuperAdmin) OR Email IN (SELECT Email FROM @AdminsGaleria))
  AND Estado <> N'Activo';
INSERT INTO @Resumen VALUES (N'Usuario (que quedan: reactivados)', @@ROWCOUNT, N'activados');

-- Un solo rol por usuario: SuperAdmin para @SuperAdmin y @OtrosSuperAdmin, AdminGaleria para @AdminsGaleria.
DECLARE @RolQueQueda TABLE (UsuarioId int PRIMARY KEY, RolId int);
INSERT INTO @RolQueQueda (UsuarioId, RolId)
SELECT u.UsuarioId, CASE WHEN u.Email IN (SELECT Email FROM @AdminsGaleria) THEN @RolAdminGaleria ELSE @RolSuperAdmin END
FROM dbo.Usuario u
WHERE u.Email = @SuperAdmin OR u.Email IN (SELECT Email FROM @OtrosSuperAdmin) OR u.Email IN (SELECT Email FROM @AdminsGaleria);

DELETE ur FROM dbo.UsuarioRoles ur JOIN @RolQueQueda q ON q.UsuarioId = ur.UsuarioId WHERE ur.RolId <> q.RolId;
INSERT INTO @Resumen VALUES (N'UsuarioRoles (otros roles de los que quedan)', @@ROWCOUNT, N'quitados');
INSERT INTO dbo.UsuarioRoles (UsuarioId, RolId, FechaCreacion, AsignadoEn)
SELECT q.UsuarioId, q.RolId, SYSUTCDATETIME(), SYSUTCDATETIME()
FROM @RolQueQueda q
WHERE NOT EXISTS (SELECT 1 FROM dbo.UsuarioRoles ur WHERE ur.UsuarioId = q.UsuarioId AND ur.RolId = q.RolId);
INSERT INTO @Resumen VALUES (N'UsuarioRoles (rol que les toca)', @@ROWCOUNT, N'asignados');

-- La clave de prueba de los AdminGaleria la conoce todo el que probó QA: deja de servir.
IF @InvalidarClavesAdmins = 1
BEGIN
    UPDATE dbo.Usuario
    SET PasswordHash = CRYPT_GEN_RANDOM(64), TokenRestablecer = NULL, TokenExpiracion = NULL,
        FechaModificacion = SYSUTCDATETIME()
    WHERE Email IN (SELECT Email FROM @AdminsGaleria);
    INSERT INTO @Resumen VALUES (N'Usuario (AdminGaleria: clave de prueba)', @@ROWCOUNT, N'invalidada');
END

-- Sin bloqueos ni intentos fallidos de las pruebas (columnas de la migración 036).
SET @n = 0;
IF COL_LENGTH(N'dbo.Usuario', N'CuentaBloqueada') IS NOT NULL
BEGIN
    EXEC sp_executesql N'
        UPDATE dbo.Usuario
        SET IntentosFallidos = 0, BloqueadoHasta = NULL, BloqueosSeguidos = 0, CuentaBloqueada = 0,
            CuentaBloqueadaEn = NULL, UltimoFalloIngreso = NULL
        WHERE Estado <> N''Eliminado'';
        SET @filas = @@ROWCOUNT;', N'@filas int OUTPUT', @filas = @n OUTPUT;
    INSERT INTO @Resumen VALUES (N'Usuario (bloqueos de prueba)', @n, N'limpiados');
END

-- Los que quedan entran a las galerías activas y a ninguna otra.
DELETE ue FROM dbo.UsuarioEmpresa ue
WHERE ue.EmpresaId NOT IN (SELECT EmpresaId FROM @GaleriasActivas);
INSERT INTO @Resumen VALUES (N'UsuarioEmpresa (galerías de demostración)', @@ROWCOUNT, N'quitadas');
INSERT INTO dbo.UsuarioEmpresa (UsuarioId, EmpresaId, Activo, FechaCreacion)
SELECT q.UsuarioId, g.EmpresaId, 1, SYSUTCDATETIME()
FROM @RolQueQueda q CROSS JOIN @GaleriasActivas g
WHERE NOT EXISTS (SELECT 1 FROM dbo.UsuarioEmpresa ue WHERE ue.UsuarioId = q.UsuarioId AND ue.EmpresaId = g.EmpresaId);
INSERT INTO @Resumen VALUES (N'UsuarioEmpresa (usuarios sin galería)', @@ROWCOUNT, N'asignadas');
UPDATE ue SET Activo = 1 FROM dbo.UsuarioEmpresa ue JOIN @RolQueQueda q ON q.UsuarioId = ue.UsuarioId
WHERE ue.Activo = 0;

-- Lo que el trigger cuida: una marca SuperAdmin activa y protegida, la de @SuperAdmin.
IF (SELECT COUNT(*) FROM dbo.Usuario WHERE IsSuperAdmin = 1 AND Estado = N'Activo') <> 1
   OR NOT EXISTS (SELECT 1 FROM dbo.Usuario WHERE Email = @SuperAdmin AND IsSuperAdmin = 1
                  AND IsProtectedSystemUser = 1 AND Estado = N'Activo')
BEGIN
    ROLLBACK TRANSACTION;
    RAISERROR(N'El traspaso del administrador no quedó bien: no se cambió nada.', 16, 1);
    RETURN;
END

-- Un usuario de las listas que no exista en la base no es un error, pero se avisa (no podría entrar).
SELECT N'AVISO: este usuario no existe en la base (crearlo después en Accesos → Usuarios)' AS Aviso, l.Email
FROM (SELECT Email FROM @OtrosSuperAdmin UNION ALL SELECT Email FROM @AdminsGaleria) l
WHERE NOT EXISTS (SELECT 1 FROM dbo.Usuario u WHERE u.Email = l.Email);

-- ── Resultado ────────────────────────────────────────────────────────────
SELECT Tabla, Filas, Accion FROM @Resumen ORDER BY Orden;

SELECT N'Quedan' AS Que,
       (SELECT COUNT(*) FROM dbo.Tienda)                        AS Tiendas,
       (SELECT COUNT(*) FROM dbo.Inquilino)                     AS Inquilinos,
       (SELECT COUNT(*) FROM dbo.Piso WHERE EmpresaId IN (SELECT EmpresaId FROM @GaleriasActivas)) AS Pisos,
       (SELECT COUNT(*) FROM dbo.ConceptoEgreso WHERE EmpresaId IN (SELECT EmpresaId FROM @GaleriasActivas)) AS Conceptos,
       (SELECT COUNT(*) FROM dbo.Padron)                        AS Contratos,
       (SELECT COUNT(*) FROM dbo.Movimiento)                    AS Movimientos,
       (SELECT COUNT(*) FROM dbo.Empresa WHERE Activo = 1)      AS GaleriasActivas;

SELECT EmpresaId, NombreComercial, Activo, Direccion, Telefono FROM dbo.Empresa ORDER BY EmpresaId;

SELECT u.Email, u.Estado, u.IsSuperAdmin, u.IsProtectedSystemUser,
       STRING_AGG(r.Name, N', ') AS Roles
FROM dbo.Usuario u
LEFT JOIN dbo.UsuarioRoles ur ON ur.UsuarioId = u.UsuarioId
LEFT JOIN dbo.Roles r ON r.RoleId = ur.RolId
WHERE u.Estado <> N'Eliminado'
GROUP BY u.Email, u.Estado, u.IsSuperAdmin, u.IsProtectedSystemUser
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
