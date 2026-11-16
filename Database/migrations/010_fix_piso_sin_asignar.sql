-- ============================================================
-- Migración 010: Asignar PisoId a registros ACTUAL sin Piso
-- EmpresaId = 3 (Galería Exportadores Antonio Bazo 1140)
-- Fecha: 2026-06-28
-- ============================================================
-- PRE-REQUISITO: ejecutar 009_fix_padron_situacion.sql primero.
--
-- Después de la migración 009, 58 registros ACTUAL quedaron
-- sin PisoId ni PisoTexto. Este script los asigna usando:
--   • Prefijo numérico del Puesto (103xx=P1, 204xx=P2, etc.)
--   • Sufijo textual en Stands (P1/P2/P3)
--   • Claves en nombre del Puesto (BAÑO 2do → Piso 2)
--   • Patrón MU-PPNN donde PP = número de piso
--
-- Quedan sin asignar (requieren revisión manual vía Fase 3):
--   MU-00xx (3 registros: 0005, 0013, 0033)
--   5506, LIBRE (2 registros)
-- ============================================================

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

BEGIN TRANSACTION;

BEGIN TRY

    DECLARE @total INT = 0;
    DECLARE @n INT;

    -- ── Puestos con prefijo numérico claro ─────────────────────

    -- 05-B → Sotano 1 (PisoId=83)
    UPDATE dbo.Padron SET PisoId=83, PisoTexto='Sotano 1', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL' AND Puesto='05-B'
      AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('05-B → Sotano 1 (', @n, ' fila)');

    -- 107-A, 103-1142, 104-105-1138 → Piso 1 (PisoId=84)
    UPDATE dbo.Padron SET PisoId=84, PisoTexto='Piso 1', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL'
      AND Puesto IN ('107-A','103-1142','104-105-1138')
      AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('107-A / 103-1142 / 104-105-1138 → Piso 1 (', @n, ' filas)');

    -- 204-A, 205-A, 205-B → Piso 2 (PisoId=85)
    UPDATE dbo.Padron SET PisoId=85, PisoTexto='Piso 2', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL'
      AND Puesto IN ('204-A','205-A','205-B')
      AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('204-A / 205-A / 205-B → Piso 2 (', @n, ' filas)');

    -- 3+06, 304-A, 310 → Piso 3 (PisoId=86)
    UPDATE dbo.Padron SET PisoId=86, PisoTexto='Piso 3', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL'
      AND Puesto IN ('3+06','304-A','310')
      AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('3+06 / 304-A / 310 → Piso 3 (', @n, ' filas)');

    -- 410, 411 → Piso 4 (PisoId=87)
    UPDATE dbo.Padron SET PisoId=87, PisoTexto='Piso 4', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL'
      AND Puesto IN ('410','411')
      AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('410 / 411 → Piso 4 (', @n, ' filas)');

    -- 809 → Piso 8 (PisoId=91)
    UPDATE dbo.Padron SET PisoId=91, PisoTexto='Piso 8', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL' AND Puesto='809'
      AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('809 → Piso 8 (', @n, ' fila)');

    -- 1401-1402 y variantes → Piso 14 (PisoId=97)
    UPDATE dbo.Padron SET PisoId=97, PisoTexto='Piso 14', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL'
      AND Puesto IN ('1401-1402','1401 - 1402','1405-1406','1405 - 1406')
      AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('1401-1402 / 1405-1406 → Piso 14 (', @n, ' filas)');

    -- ── BAÑO (claves en nombre del puesto) ─────────────────────

    -- BAÑO / BAÑO 2do → Piso 2 (PisoId=85)
    UPDATE dbo.Padron SET PisoId=85, PisoTexto='Piso 2', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL'
      AND Puesto IN ('BAÑO','BAÑO 2do')
      AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('BAÑO / BAÑO 2do → Piso 2 (', @n, ' filas)');

    -- BAÑO 5to → Piso 5 (PisoId=88)
    UPDATE dbo.Padron SET PisoId=88, PisoTexto='Piso 5', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL' AND Puesto='BAÑO 5to'
      AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('BAÑO 5to → Piso 5 (', @n, ' fila)');

    -- ── Stands / STD (sufijo Px en nombre del puesto) ──────────

    -- Sin sufijo o Sotano 1: Stand #2, Stand #3, Stand #1 BAÑO, St 1
    -- (histórico: Stand # 1-2-3 → Sotano 1; Stand #2/3 en datos.xlsx → Sotano 1)
    UPDATE dbo.Padron SET PisoId=83, PisoTexto='Sotano 1', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL'
      AND Puesto IN ('Stand #2','Stand #3','Stand #1 BAÑO','St 1')
      AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('Stand #2/3 / St 1 → Sotano 1 (', @n, ' filas)');

    -- Piso 1: Stand #4, STD 1 P1, STD 1-2-3 , P1, ST 2,3,4 P1
    -- (datos.xlsx: Stand #4 → 1er piso; histórico STD-P1 → PisoId=84)
    UPDATE dbo.Padron SET PisoId=84, PisoTexto='Piso 1', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL'
      AND Puesto IN ('Stand #4','STD 1 P1','STD 1-2-3 , P1','ST 2,3,4 P1')
      AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('Stand #4 / STD P1 → Piso 1 (', @n, ' filas)');

    -- Piso 2: St 2,3 P2
    UPDATE dbo.Padron SET PisoId=85, PisoTexto='Piso 2', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL' AND Puesto='St 2,3 P2'
      AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('St 2,3 P2 → Piso 2 (', @n, ' fila)');

    -- Piso 3: STD 1 - P 3
    UPDATE dbo.Padron SET PisoId=86, PisoTexto='Piso 3', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL' AND Puesto='STD 1 - P 3'
      AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('STD 1 - P 3 → Piso 3 (', @n, ' fila)');

    -- ── MU-PPNN : primeros 2 dígitos del número = piso ─────────
    -- Patrón: MU-0106 → PP=01 → Piso 1  |  MU-0210 → PP=02 → Piso 2  etc.
    -- MU-00xx (0005, 0013, 0033) se omiten: piso 0 no existe en Piso.

    UPDATE dbo.Padron SET PisoId=84, PisoTexto='Piso 1', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL' AND Puesto LIKE 'MU-01%' AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('MU-01xx → Piso 1 (', @n, ' filas)');

    UPDATE dbo.Padron SET PisoId=85, PisoTexto='Piso 2', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL' AND Puesto LIKE 'MU-02%' AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('MU-02xx → Piso 2 (', @n, ' filas)');

    UPDATE dbo.Padron SET PisoId=86, PisoTexto='Piso 3', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL' AND Puesto LIKE 'MU-03%' AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('MU-03xx → Piso 3 (', @n, ' filas)');

    UPDATE dbo.Padron SET PisoId=87, PisoTexto='Piso 4', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL' AND Puesto LIKE 'MU-04%' AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('MU-04xx → Piso 4 (', @n, ' filas)');

    UPDATE dbo.Padron SET PisoId=88, PisoTexto='Piso 5', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL' AND Puesto LIKE 'MU-05%' AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('MU-05xx → Piso 5 (', @n, ' filas)');

    UPDATE dbo.Padron SET PisoId=98, PisoTexto='Piso 15', FechaModificacion=GETDATE()
    WHERE EmpresaId=3 AND Situacion='ACTUAL' AND Puesto LIKE 'MU-15%' AND PisoId IS NULL;
    SET @n=@@ROWCOUNT; SET @total=@total+@n;
    IF @n>0 PRINT CONCAT('MU-15xx → Piso 15 (', @n, ' filas)');

    -- ── Resumen ────────────────────────────────────────────────
    PRINT '';
    PRINT CONCAT('Total filas actualizadas: ', @total);

    -- Ver los que quedaron sin piso (necesitan revisión manual)
    PRINT '';
    PRINT '=== SIN PISO ASIGNADO (requieren Fase 3 admin) ===';
    SELECT Puesto, Nombre, MontoAlquiler
    FROM dbo.Padron
    WHERE EmpresaId=3 AND Situacion='ACTUAL'
      AND PisoId IS NULL AND (PisoTexto IS NULL OR PisoTexto='')
      AND Puesto NOT IN ('PR-001','Alex','alex1','00001','20007','20008','20009')
    ORDER BY Puesto;

    COMMIT TRANSACTION;
    PRINT '';
    PRINT '✔ Migración 010 completada.';

END TRY
BEGIN CATCH
    ROLLBACK TRANSACTION;
    PRINT CONCAT('✘ ERROR — rollback ejecutado: ', ERROR_MESSAGE());
    THROW;
END CATCH;
GO
