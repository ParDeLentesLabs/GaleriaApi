-- =============================================================================================================
-- 043 · Orden de las galerías (12/11/2026)
-- Las galerías salen en las listas (elegir galería, Accesos, cambiar de galería) en el orden que fija el SuperAdmin
-- arrastrándolas en Accesos → Galerías. Hasta ahora salían por nombre comercial.
-- La API lo aplica sola al arrancar (EsquemaFase2.SqlAjustes); este archivo queda como referencia.
--   Orden   1 = la primera. La galería sin orden (una creada después en la base) va al final hasta que se le dé uno;
--           cada arranque de la API la pone detrás de la última.
-- =============================================================================================================
IF COL_LENGTH('dbo.Empresa', 'Orden') IS NULL
    ALTER TABLE dbo.Empresa ADD Orden int NULL;
GO
-- Las que no tienen orden van al final, en el orden por nombre en que salían hasta ahora (las activas primero).
WITH sin_orden AS (
    SELECT EmpresaId,
           ROW_NUMBER() OVER (ORDER BY Activo DESC, NombreComercial, RazonSocial, EmpresaId) AS n
    FROM dbo.Empresa
    WHERE Orden IS NULL)
UPDATE e
   SET Orden = (SELECT ISNULL(MAX(Orden), 0) FROM dbo.Empresa) + s.n
  FROM dbo.Empresa e
  JOIN sin_orden s ON s.EmpresaId = e.EmpresaId;
GO
