/*
    022 — Arbitrios: tiendas desmarcadas en el histórico
    ------------------------------------------------------------------
    Al guardar los arbitrios de un período se puede desmarcar una tienda con contrato
    para no cobrarle ese mes. La tienda queda en la foto de la generación con su
    importe y el resultado EXCLUIDA; la cabecera cuenta cuántas fueron.

    Idempotente: la aplicación también agrega la columna al vuelo si falta.
*/

IF COL_LENGTH('dbo.ArbitrioGeneracion', 'Excluidas') IS NULL
    ALTER TABLE dbo.ArbitrioGeneracion
        ADD Excluidas int NOT NULL CONSTRAINT DF_ArbitrioGeneracion_Excluidas DEFAULT 0;
GO
