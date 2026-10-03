/*
    034 — Un número de adenda por contrato
    --------------------------------------
    dbo.ContratoAmpliacion numera las adendas de cada contrato (1, 2…) bajo el candado de la tienda; el índice único lo
    asegura también ante cualquier otro camino (B-33 del CODIGO 123). La API además rechaza la misma ampliación repetida
    en unos segundos (doble envío).

    Si ya hubiera números repetidos el índice no se crea: hay que revisarlos a mano antes.

    Idempotente: la aplicación también lo crea al vuelo (Infrastructure/Repositories/EsquemaFase2.cs).
*/

IF OBJECT_ID('dbo.ContratoAmpliacion', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_ContratoAmpliacion_Numero'
                                             AND object_id = OBJECT_ID('dbo.ContratoAmpliacion'))
   AND NOT EXISTS (SELECT 1 FROM dbo.ContratoAmpliacion GROUP BY EmpresaId, PadronId, Numero HAVING COUNT(*) > 1)
    CREATE UNIQUE INDEX UX_ContratoAmpliacion_Numero ON dbo.ContratoAmpliacion (EmpresaId, PadronId, Numero);
GO
