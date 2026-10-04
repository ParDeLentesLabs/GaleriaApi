/*
    033 — Contrato a futuro y ampliación de plazo con adenda
    ---------------------------------------------------------
    Una tienda puede tener, además del contrato vigente, uno firmado por adelantado que empieza cuando
    termina el vigente: queda con Padron.Situacion = 'FUTURO' (EstadoContrato 'ACTIVO') hasta su fecha de
    inicio, y ese día la API lo pasa a ACTUAL y deja VENCIDO al anterior (ContratosFuturosHostedService).
    No hace falta tocar el CHECK de EstadoContrato: Situacion es texto libre.

    dbo.ContratoAmpliacion: cada ampliación de plazo de un mismo contrato (adenda N° 1, 2…): el fin anterior,
    el nuevo, los meses que se sumaron, el pago mensual acordado para ellos, quién la hizo y cuándo (UTC). Con
    eso se imprime la adenda y se muestra en el historial.

    dbo.ContratoDescarga acepta además ADENDA_DOC y ADENDA_PDF: la descarga de una adenda queda registrada
    aparte de la del contrato.

    Idempotente: la aplicación también crea la tabla al vuelo si falta
    (Infrastructure/Repositories/EsquemaFase2.cs).
*/

IF OBJECT_ID('dbo.ContratoAmpliacion', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ContratoAmpliacion (
        ContratoAmpliacionId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ContratoAmpliacion PRIMARY KEY,
        EmpresaId        int            NOT NULL,
        PadronId         int            NOT NULL,
        Reg              int            NULL,
        Tienda           nvarchar(40)   NOT NULL,
        Numero           int            NOT NULL,
        FechaFinAnterior date           NOT NULL,
        FechaFinNueva    date           NOT NULL,
        MesesAnteriores  int            NOT NULL,
        MesesAgregados   int            NOT NULL,
        PagoMensual      decimal(18,2)  NOT NULL,
        Moneda           nvarchar(20)   NULL,
        Observacion      nvarchar(400)  NULL,
        Usuario          nvarchar(100)  NULL,
        FechaRegistro    datetime2(0)   NOT NULL CONSTRAINT DF_ContratoAmpliacion_Fecha DEFAULT SYSUTCDATETIME()
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ContratoAmpliacion_Padron'
                                           AND object_id = OBJECT_ID('dbo.ContratoAmpliacion'))
    CREATE INDEX IX_ContratoAmpliacion_Padron ON dbo.ContratoAmpliacion (EmpresaId, PadronId);
GO

IF EXISTS (SELECT 1 FROM sys.check_constraints
           WHERE name = 'CK_ContratoDescarga_Tipo' AND parent_object_id = OBJECT_ID('dbo.ContratoDescarga')
             AND definition NOT LIKE '%ADENDA[_]PDF%')
BEGIN
    ALTER TABLE dbo.ContratoDescarga DROP CONSTRAINT CK_ContratoDescarga_Tipo;
    ALTER TABLE dbo.ContratoDescarga ADD CONSTRAINT CK_ContratoDescarga_Tipo
        CHECK (TipoArchivo IN ('WORD', 'PDF', 'ADENDA_DOC', 'ADENDA_PDF'));
END
GO
