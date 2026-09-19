/*
    027 — Registro de renovaciones de contrato y de memorándums emitidos
    ---------------------------------------------------------------------
    dbo.ContratoRenovacion: cada renovación guarda qué contrato (Reg) se renovó, cuál lo reemplaza,
    el plazo y el precio acordados, quién la hizo y cuándo (UTC). Es la base del historial del
    cliente; antes la renovación solo se podía adivinar por fechas.

    dbo.MemorandumEmision y dbo.MemorandumCarta: cada memorándum emitido (alquiler o
    mantenimiento) con su número, fecha, nota y el contenido exacto que se imprimió, para
    reimprimirlo igual y saber a qué inquilinos se les escribió.

    Idempotente: la aplicación también crea todo esto al vuelo si falta
    (Infrastructure/Repositories/EsquemaFase2.cs).
*/

IF OBJECT_ID('dbo.ContratoRenovacion', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ContratoRenovacion (
        ContratoRenovacionId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ContratoRenovacion PRIMARY KEY,
        EmpresaId        int            NOT NULL,
        PadronAnteriorId int            NOT NULL,   -- contrato renovado
        RegAnterior      int            NULL,
        PadronNuevoId    int            NOT NULL,   -- contrato que lo reemplaza
        RegNuevo         int            NULL,
        Tienda           nvarchar(40)   NOT NULL,
        FechaInicio      date           NULL,
        FechaFin         date           NULL,
        NumeroMeses      int            NOT NULL,
        PagoMensual      decimal(18,2)  NOT NULL,
        Moneda           nvarchar(20)   NULL,
        Usuario          nvarchar(100)  NULL,
        FechaRegistro    datetime2(0)   NOT NULL CONSTRAINT DF_ContratoRenovacion_Fecha DEFAULT SYSUTCDATETIME()
    );
END;
GO

IF OBJECT_ID('dbo.MemorandumEmision', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.MemorandumEmision (
        MemorandumEmisionId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MemorandumEmision PRIMARY KEY,
        EmpresaId        int            NOT NULL,
        Tipo             nvarchar(20)   NOT NULL,   -- ALQUILER | MANTENIMIENTO
        Anio             int            NOT NULL,
        Numero           nvarchar(30)   NOT NULL,
        Fecha            date           NOT NULL,   -- fecha de la carta
        Periodo          nvarchar(40)   NULL,       -- mantenimiento: mes y año
        Criterio         nvarchar(400)  NULL,       -- rango de R3, agrupación...
        Nota             nvarchar(1000) NULL,
        Cartas           int            NOT NULL,
        TotalSoles       decimal(18,2)  NOT NULL,
        TotalDolares     decimal(18,2)  NOT NULL,
        Contenido        nvarchar(max)  NOT NULL,   -- JSON con las cartas tal como se imprimieron
        Usuario          nvarchar(100)  NULL,
        FechaRegistro    datetime2(0)   NOT NULL CONSTRAINT DF_MemorandumEmision_Fecha DEFAULT SYSUTCDATETIME()
    );
END;
GO

IF OBJECT_ID('dbo.MemorandumCarta', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.MemorandumCarta (
        MemorandumCartaId   int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MemorandumCarta PRIMARY KEY,
        MemorandumEmisionId int            NOT NULL
            CONSTRAINT FK_MemorandumCarta_Emision REFERENCES dbo.MemorandumEmision (MemorandumEmisionId),
        EmpresaId           int            NOT NULL,
        Clave               nvarchar(120)  NOT NULL,   -- inquilino: D:dni, R:ruc, I:ficha o N:nombre
        Nombre              nvarchar(200)  NULL,
        Tiendas             nvarchar(400)  NULL,
        Regs                nvarchar(400)  NULL,
        TotalSoles          decimal(18,2)  NOT NULL,
        TotalDolares        decimal(18,2)  NOT NULL
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ContratoRenovacion_Anterior'
                                           AND object_id = OBJECT_ID('dbo.ContratoRenovacion'))
    CREATE INDEX IX_ContratoRenovacion_Anterior ON dbo.ContratoRenovacion (EmpresaId, PadronAnteriorId);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ContratoRenovacion_Nuevo'
                                           AND object_id = OBJECT_ID('dbo.ContratoRenovacion'))
    CREATE INDEX IX_ContratoRenovacion_Nuevo ON dbo.ContratoRenovacion (EmpresaId, PadronNuevoId);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MemorandumEmision_Numero'
                                           AND object_id = OBJECT_ID('dbo.MemorandumEmision'))
    CREATE INDEX IX_MemorandumEmision_Numero ON dbo.MemorandumEmision (EmpresaId, Tipo, Anio, Numero);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MemorandumCarta_Clave'
                                           AND object_id = OBJECT_ID('dbo.MemorandumCarta'))
    CREATE INDEX IX_MemorandumCarta_Clave ON dbo.MemorandumCarta (EmpresaId, Clave);
GO
