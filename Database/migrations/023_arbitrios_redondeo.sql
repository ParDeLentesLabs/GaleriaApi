/*
    023 — Arbitrios: guardados en soles enteros
    ------------------------------------------------------------------
    La pantalla tiene un botón «Redondear». Si está activo al guardar, todos los importes del
    guardado (los calculados y los escritos a mano) quedan en soles enteros, como hacía el
    sistema anterior; si no, con céntimos. La cabecera anota cuál se usó.

    Idempotente: la aplicación también agrega la columna al vuelo si falta.
*/

IF COL_LENGTH('dbo.ArbitrioGeneracion', 'Redondeo') IS NULL
    ALTER TABLE dbo.ArbitrioGeneracion
        ADD Redondeo bit NOT NULL CONSTRAINT DF_ArbitrioGeneracion_Redondeo DEFAULT 0;
GO
