-- ============================================================
-- Migración 041: versiones de la plantilla del contrato y contrato firmado (escaneado)
--
-- 1. dbo.PlantillaContratoVersion: cada guardado de la plantilla deja una versión (no se edita ni se borra).
--    dbo.PlantillaContrato guardaba una sola por galería y cada cambio pisaba al anterior: un contrato viejo, al
--    volver a imprimirse, salía con las cláusulas de hoy.
-- 2. dbo.ContratoPlantilla: la versión con que se imprime cada contrato. Se fija al registrarlo (ALTA, RENOVACION);
--    los de antes, la primera vez que se imprimen (PRIMERA_IMPRESION) o al guardarse una versión nueva (ANTERIOR).
-- 3. dbo.ContratoArchivo: el contrato firmado a mano y escaneado, y las adendas firmadas. El archivo va al disco
--    (UploadSettings:BasePath/contratos/{EmpresaId}/{PadronId}/); quitarlo no lo borra.
--
-- La API crea todo esto sola al arrancar (EsquemaFase2.cs); este archivo queda como referencia y para aplicarlo a
-- mano. Cualquier cambio va en los dos sitios. Horas: las de Lima.
-- ============================================================

IF OBJECT_ID('dbo.PlantillaContratoVersion', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PlantillaContratoVersion (
        PlantillaContratoVersionId int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_PlantillaContratoVersion PRIMARY KEY,
        EmpresaId                  int            NOT NULL,
        Version                    int            NOT NULL,
        Clausulas                  nvarchar(max)  NOT NULL,
        Usuario                    nvarchar(150)  NULL,
        FechaRegistro              datetime2(0)   NOT NULL
            CONSTRAINT DF_PlantillaContratoVersion_Fecha DEFAULT (CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime2(0)))
    );
    CREATE UNIQUE INDEX UX_PlantillaContratoVersion ON dbo.PlantillaContratoVersion (EmpresaId, Version);
    PRINT 'Tabla PlantillaContratoVersion creada.';
END
GO

IF OBJECT_ID('dbo.ContratoPlantilla', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ContratoPlantilla (
        EmpresaId                  int            NOT NULL,
        PadronId                   int            NOT NULL,
        PlantillaContratoVersionId int            NOT NULL
            CONSTRAINT FK_ContratoPlantilla_Version REFERENCES dbo.PlantillaContratoVersion (PlantillaContratoVersionId),
        Origen                     nvarchar(20)   NOT NULL,   -- ALTA | RENOVACION | PRIMERA_IMPRESION | ANTERIOR
        FechaRegistro              datetime2(0)   NOT NULL
            CONSTRAINT DF_ContratoPlantilla_Fecha DEFAULT (CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime2(0))),
        CONSTRAINT PK_ContratoPlantilla PRIMARY KEY (EmpresaId, PadronId)
    );
    PRINT 'Tabla ContratoPlantilla creada.';
END
GO

IF OBJECT_ID('dbo.ContratoArchivo', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ContratoArchivo (
        ContratoArchivoId    int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_ContratoArchivo PRIMARY KEY,
        EmpresaId            int            NOT NULL,
        PadronId             int            NOT NULL,
        ContratoAmpliacionId int            NULL,
        NombreOriginal       nvarchar(260)  NOT NULL,
        ContentType          nvarchar(100)  NOT NULL,
        TamanioBytes         bigint         NOT NULL,
        RutaRelativa         nvarchar(400)  NOT NULL,
        Observacion          nvarchar(200)  NULL,
        Usuario              nvarchar(100)  NULL,
        UsuarioId            int            NULL,
        FechaRegistro        datetime2(0)   NOT NULL
            CONSTRAINT DF_ContratoArchivo_Fecha DEFAULT (CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime2(0))),
        Quitado              bit            NOT NULL CONSTRAINT DF_ContratoArchivo_Quitado DEFAULT (0),
        QuitadoPor           nvarchar(100)  NULL,
        QuitadoEl            datetime2(0)   NULL,
        MotivoQuitado        nvarchar(400)  NULL
    );
    CREATE INDEX IX_ContratoArchivo_Padron ON dbo.ContratoArchivo (EmpresaId, PadronId, Quitado);
    PRINT 'Tabla ContratoArchivo creada.';
END
GO

-- La plantilla que ya tenía guardada cada galería pasa a ser su versión 1 (con su fecha y su autor).
IF OBJECT_ID('dbo.PlantillaContrato', 'U') IS NOT NULL
    INSERT INTO dbo.PlantillaContratoVersion (EmpresaId, Version, Clausulas, Usuario, FechaRegistro)
    SELECT p.EmpresaId, 1, p.Clausulas, p.ModificadoPor,
           CAST(SWITCHOFFSET(TODATETIMEOFFSET(p.FechaModificacion, '+00:00'), '-05:00') AS datetime2(0))
    FROM dbo.PlantillaContrato p
    WHERE NOT EXISTS (SELECT 1 FROM dbo.PlantillaContratoVersion v WHERE v.EmpresaId = p.EmpresaId);
GO

PRINT 'Migración 041 completada.';
