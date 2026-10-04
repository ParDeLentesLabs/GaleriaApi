/*
    035 — Histórico del factor del agua (soles por m³)
    ---------------------------------------------------
    La pantalla de Deuda de Agua arrancaba siempre con el factor en 1.00 y el factor no se guardaba en
    ningún lado: si nadie lo corregía a mano, las lecturas nuevas se cobraban a S/ 1.00 por m³ aunque el
    mes anterior se hubieran cobrado a 2.50 (B-51 del CODIGO 123).

      dbo.FactorServicio   un registro cada vez que se guardan lecturas con un factor distinto del
                           último (quién y cuándo, hora de Lima). La pantalla abre con el último; sin
                           histórico, lo deduce de las lecturas guardadas (importe ÷ consumo).

    La API crea la tabla al arrancar (EsquemaFase2), así que este script es para dejar constancia y
    para las bases que no pasan por la API.
*/
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF OBJECT_ID('dbo.FactorServicio', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.FactorServicio (
        FactorServicioId int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_FactorServicio PRIMARY KEY,
        EmpresaId        int            NOT NULL,
        Servicio         nvarchar(10)   NOT NULL CONSTRAINT CK_FactorServicio_Servicio CHECK (Servicio IN (N'AGUA', N'LUZ')),
        Factor           decimal(18,4)  NOT NULL CONSTRAINT CK_FactorServicio_Factor CHECK (Factor > 0),
        Usuario          nvarchar(100)  NULL,
        FechaRegistro    datetime2(0)   NOT NULL
            CONSTRAINT DF_FactorServicio_Fecha DEFAULT (CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00') AS datetime2(0)))
    );

    CREATE INDEX IX_FactorServicio_Empresa_Servicio ON dbo.FactorServicio (EmpresaId, Servicio, FactorServicioId DESC);
END
GO
