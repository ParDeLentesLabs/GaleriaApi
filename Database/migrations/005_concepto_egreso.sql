-- ============================================================
-- Migración 005: Tabla dbo.ConceptoEgreso
-- Reemplaza planCuentasMock.js — maestro de conceptos para egreso de caja
-- ============================================================
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ConceptoEgreso' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.ConceptoEgreso (
        ConceptoEgresoId  INT IDENTITY(1,1) NOT NULL,
        EmpresaId         INT           NOT NULL,
        Codigo            NVARCHAR(20)  NOT NULL,
        Cuenta            NVARCHAR(100) NOT NULL,
        Descripcion       NVARCHAR(200) NOT NULL DEFAULT '',
        Grupo             NVARCHAR(50)  NOT NULL DEFAULT 'ALQUILER',
        Activo            BIT           NOT NULL DEFAULT 1,
        FechaCreacion     DATETIME      NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT PK_ConceptoEgreso PRIMARY KEY (ConceptoEgresoId),
        CONSTRAINT UX_ConceptoEgreso_Empresa_Codigo UNIQUE (EmpresaId, Codigo),
        CONSTRAINT FK_ConceptoEgreso_Empresa FOREIGN KEY (EmpresaId)
            REFERENCES dbo.Empresa(EmpresaId)
    );
    PRINT 'Tabla dbo.ConceptoEgreso creada.';

    -- Seed desde planCuentasMock.js (tc='S' = salida/egreso)
    INSERT INTO dbo.ConceptoEgreso (EmpresaId, Codigo, Cuenta, Descripcion, Grupo)
    SELECT e.EmpresaId, c.Codigo, c.Cuenta, c.Descripcion, c.Grupo
    FROM dbo.Empresa e
    CROSS JOIN (VALUES
        ('V-G001',  'GUAYABO',      'GASTOS GUAYABO',              'ALQUILER'),
        ('J-JA001', 'JACINTO',      '',                            'ALQUILER'),
        ('YH001',   'JASON',        '',                            'ALQUILER'),
        ('J001',    'JAYER',        '',                            'ALQUILER'),
        ('JV001',   'JOVANNA',      '',                            'ALQUILER'),
        ('J-0021',  'JULIA',        '',                            'ALQUILER'),
        ('VA002',   'MANTENIMIENTO','',                            'MANTENIMIENTO'),
        ('E006',    'MANTENIMIENTO','',                            'MANTENIMIENTO'),
        ('PAR001',  'PARINACOCHAS', '',                            'MANTENIMIENTO'),
        ('E005',    'SEGURIDAD',    '',                            'ALQUILER'),
        ('V-TACNA', 'TACNA',        'LUZ.SERVICIOS TERRENO TACNA', 'MANTENIMIENTO'),
        ('VA-003',  'V- Bancos',    'Pagos de prestamo bancario',  'ALQUILER'),
        ('V-BELGICA','V-BELGICA',   '',                            'ALQUILER'),
        ('VA-002',  'V-Cieneguilla','Cieneguilla sedapal',         'ALQUILER')
    ) AS c(Codigo, Cuenta, Descripcion, Grupo)
    WHERE e.Activo = 1;

    PRINT CONCAT('ConceptoEgreso seed insertado: ', @@ROWCOUNT, ' registros.');
END
ELSE
    PRINT 'Tabla dbo.ConceptoEgreso ya existe.';
GO

PRINT 'Migración 005 completada.';
GO
