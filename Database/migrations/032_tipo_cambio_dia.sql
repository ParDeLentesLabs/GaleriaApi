/*
    032 — Tipo de cambio del día (el que se usa para convertir los cobros en dólares)
    ------------------------------------------------------------------------------
    El tipo de cambio que se ve en la cabecera del sistema es referencial (lo publica un
    servicio externo) y el de SUNAT sirve para los impuestos. Para la caja hace falta uno
    que escriba la propia oficina: se carga una vez al día, vale todo el día y solo cambia
    si alguien lo corrige desde Mantenimiento → Tipo de Cambio.

      dbo.TipoCambioDia    un registro por cada valor guardado (el histórico completo).
                           El vigente de cada fecha es el último, marcado con Vigente = 1.
      Movimiento.TipoCambioDiaId  el cobro en dólares guarda con qué tipo de cambio se
                           convirtió, para poder rehacer la conversión mucho después.

    La API crea la tabla y la columna al arrancar (EsquemaFase2), así que este script es
    para dejar constancia y para las bases que no pasan por la API.
*/
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF OBJECT_ID('dbo.TipoCambioDia', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.TipoCambioDia (
        TipoCambioDiaId int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_TipoCambioDia PRIMARY KEY,
        EmpresaId       int            NOT NULL,
        Fecha           date           NOT NULL,
        Valor           decimal(10,4)  NOT NULL CONSTRAINT CK_TipoCambioDia_Valor CHECK (Valor > 0),
        Vigente         bit            NOT NULL CONSTRAINT DF_TipoCambioDia_Vigente DEFAULT (1),
        Usuario         nvarchar(100)  NULL,
        Observacion     nvarchar(200)  NULL,
        FechaRegistro   datetime2(0)   NOT NULL CONSTRAINT DF_TipoCambioDia_Fecha DEFAULT (SYSDATETIME())
    );

    CREATE INDEX IX_TipoCambioDia_Empresa_Fecha ON dbo.TipoCambioDia (EmpresaId, Fecha, Vigente);
END
GO

IF COL_LENGTH('dbo.Movimiento', 'TipoCambioDiaId') IS NULL
    ALTER TABLE dbo.Movimiento ADD TipoCambioDiaId int NULL;
GO

SELECT 'TipoCambioDia' AS Tabla, COUNT(*) AS Filas FROM dbo.TipoCambioDia;
SELECT COL_LENGTH('dbo.Movimiento', 'TipoCambioDiaId') AS ColumnaEnMovimiento;
