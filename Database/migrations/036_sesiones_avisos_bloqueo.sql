-- ============================================================
-- 036 — Sesiones del servidor, avisos de seguridad y bloqueo de cuentas
--
-- S-09  Bloqueo por intentos fallidos: 5 claves incorrectas seguidas bloquean la cuenta 5 minutos; otras 5 después la
--       bloquean hasta que un SuperAdmin la desbloquee (y se le avisa).
-- S-11  Sesiones del servidor: un token de acceso solo sirve mientras su sesión siga abierta (cierre por inactividad a
-- F-02  los 30 minutos, límite de 12 horas, cierre al salir y cuando la administración cambia algo de esa persona).
--
-- La API lo aplica sola al arrancar (EsquemaFase2.AsegurarAsync); este archivo es el equivalente para aplicarlo a mano.
-- Es idempotente.
-- ============================================================

SET NOCOUNT ON;
GO

-- 1. Sesiones de trabajo (todas las horas en UTC)
IF OBJECT_ID('dbo.SesionUsuario', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.SesionUsuario (
        SesionId           uniqueidentifier NOT NULL CONSTRAINT PK_SesionUsuario PRIMARY KEY,
        UsuarioId          int              NOT NULL,
        EmpresaId          int              NULL,
        InicioUtc          datetime2(0)     NOT NULL,
        UltimaActividadUtc datetime2(0)     NOT NULL,
        ExpiraEnUtc        datetime2(0)     NOT NULL,
        CerradaEnUtc       datetime2(0)     NULL,
        MotivoCierre       nvarchar(40)     NULL,
        Ip                 nvarchar(64)     NULL,
        Navegador          nvarchar(300)    NULL
    );
    CREATE INDEX IX_SesionUsuario_Usuario ON dbo.SesionUsuario (UsuarioId, CerradaEnUtc);
    CREATE INDEX IX_SesionUsuario_Vencimiento ON dbo.SesionUsuario (ExpiraEnUtc);
END
GO

-- 2. Avisos para los SuperAdmin (cuenta bloqueada por intentos fallidos)
IF OBJECT_ID('dbo.AvisoSeguridad', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.AvisoSeguridad (
        AvisoSeguridadId int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_AvisoSeguridad PRIMARY KEY,
        Tipo             nvarchar(40)   NOT NULL,
        UsuarioId        int            NULL,
        Titulo           nvarchar(200)  NOT NULL,
        Detalle          nvarchar(1000) NULL,
        FechaUtc         datetime2(0)   NOT NULL CONSTRAINT DF_AvisoSeguridad_Fecha DEFAULT (SYSUTCDATETIME()),
        Atendido         bit            NOT NULL CONSTRAINT DF_AvisoSeguridad_Atendido DEFAULT (0),
        AtendidoPor      int            NULL,
        AtendidoUtc      datetime2(0)   NULL
    );
    CREATE INDEX IX_AvisoSeguridad_Pendientes ON dbo.AvisoSeguridad (Atendido, AvisoSeguridadId DESC);
END
GO

-- 3. Bloqueo por intentos fallidos en dbo.Usuario. IntentosFallidos y BloqueadoHasta ya existían sin usar.
IF COL_LENGTH('dbo.Usuario', 'BloqueosSeguidos') IS NULL
    ALTER TABLE dbo.Usuario ADD BloqueosSeguidos int NOT NULL CONSTRAINT DF_Usuario_BloqueosSeguidos DEFAULT (0);
GO
IF COL_LENGTH('dbo.Usuario', 'CuentaBloqueada') IS NULL
    ALTER TABLE dbo.Usuario ADD CuentaBloqueada bit NOT NULL CONSTRAINT DF_Usuario_CuentaBloqueada DEFAULT (0);
GO
IF COL_LENGTH('dbo.Usuario', 'CuentaBloqueadaEn') IS NULL
    ALTER TABLE dbo.Usuario ADD CuentaBloqueadaEn datetime2 NULL;
GO
IF COL_LENGTH('dbo.Usuario', 'UltimoFalloIngreso') IS NULL
    ALTER TABLE dbo.Usuario ADD UltimoFalloIngreso datetimeoffset NULL;
GO

-- ============================================================
-- Desbloqueo de emergencia (si todos los SuperAdmin quedaran bloqueados y nadie pudiera entrar a Accesos).
-- Reemplazar el correo y correrlo con la API detenida o en marcha, da igual:
--
--   UPDATE dbo.Usuario
--   SET IntentosFallidos = 0, BloqueadoHasta = NULL, BloqueosSeguidos = 0,
--       CuentaBloqueada = 0, CuentaBloqueadaEn = NULL, UltimoFalloIngreso = NULL
--   WHERE Email = N'correo@ejemplo.com';
-- ============================================================
