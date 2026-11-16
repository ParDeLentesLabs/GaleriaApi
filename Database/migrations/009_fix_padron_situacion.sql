-- ============================================================
-- Migración 009: Corrección de Situacion en dbo.Padron
-- EmpresaId = 3 (Galería Exportadores Antonio Bazo 1140)
-- Fecha: 2026-06-28
-- ============================================================
-- PROBLEMA:
--   dbo.Padron tiene 4721 filas (histórico completo de contratos),
--   pero solo 17 con Situacion='ACTUAL'. FoxPro tenía ~224 activas.
--
-- HEURÍSTICA:
--   Para cada Puesto, el registro con MAX(Reg) es el contrato
--   más reciente (el actual). Los demás son histórico (VENCIDO).
--
-- RESULTADO ESPERADO:
--   ~224 ACTUAL, ~5 LIBRE, el resto VENCIDO
--   + 3 puestos faltantes insertados como LIBRE
--
-- REVERSIÓN: ver sección ROLLBACK al final del archivo
-- ============================================================

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

BEGIN TRANSACTION;

BEGIN TRY

    -- ── PASO 0: Backup de situaciones originales ────────────────
    IF OBJECT_ID('dbo.Padron_Situacion_Bak20260628', 'U') IS NULL
    BEGIN
        SELECT PadronId, Puesto, Nombre, Situacion
        INTO dbo.Padron_Situacion_Bak20260628
        FROM dbo.Padron
        WHERE EmpresaId = 3;

        DECLARE @bakCount INT = @@ROWCOUNT;
        PRINT CONCAT('PASO 0 — Backup creado: ', @bakCount, ' filas → dbo.Padron_Situacion_Bak20260628');
    END
    ELSE
    BEGIN
        PRINT 'PASO 0 — Backup ya existía, se conserva sin cambios.';
    END

    -- ── PASO 1: Históricos → VENCIDO ────────────────────────────
    -- Para cada Puesto, todos los registros que NO son el más
    -- reciente (rn > 1) pasan a VENCIDO.
    UPDATE dbo.Padron
    SET Situacion         = 'VENCIDO',
        FechaModificacion = GETDATE()
    WHERE PadronId IN (
        SELECT PadronId
        FROM (
            SELECT PadronId,
                   ROW_NUMBER() OVER (
                       PARTITION BY Puesto
                       ORDER BY Reg DESC, PadronId DESC
                   ) AS rn
            FROM dbo.Padron
            WHERE EmpresaId = 3
              AND Puesto NOT IN ('PR-001','Alex','alex1','00001',
                                 '20007','20008','20009')
              AND PadronId NOT IN (20008,20009,20010,20011,20012,
                                   20013,19698,19699,21010)
        ) sub
        WHERE rn > 1
    );

    PRINT CONCAT('PASO 1 — Históricos → VENCIDO: ', @@ROWCOUNT, ' filas');

    -- ── PASO 2: Contrato vigente → ACTUAL o LIBRE ───────────────
    -- El registro con rn=1 (MAX Reg) es el contrato en vigor.
    -- ACTUAL si tiene Nombre real; LIBRE si dice 'LIBRE' o está vacío.
    UPDATE dbo.Padron
    SET Situacion = CASE
            WHEN NULLIF(TRIM(Nombre), '') IS NULL THEN 'LIBRE'
            WHEN Nombre LIKE '%LIBRE%'            THEN 'LIBRE'
            ELSE 'ACTUAL'
        END,
        FechaModificacion = GETDATE()
    WHERE PadronId IN (
        SELECT PadronId
        FROM (
            SELECT PadronId,
                   ROW_NUMBER() OVER (
                       PARTITION BY Puesto
                       ORDER BY Reg DESC, PadronId DESC
                   ) AS rn
            FROM dbo.Padron
            WHERE EmpresaId = 3
              AND Puesto NOT IN ('PR-001','Alex','alex1','00001',
                                 '20007','20008','20009')
              AND PadronId NOT IN (20008,20009,20010,20011,20012,
                                   20013,19698,19699,21010)
        ) sub
        WHERE rn = 1
    );

    PRINT CONCAT('PASO 2 — Vigentes → ACTUAL/LIBRE: ', @@ROWCOUNT, ' filas');

    -- ── PASO 3: Insertar puestos faltantes como LIBRE ───────────
    -- Estos 3 puestos existen en datos.xlsx pero no en SQL Server.
    -- PisoId ref: 83=Sotano1, 86=Piso3, 97=Piso14

    IF NOT EXISTS (
        SELECT 1 FROM dbo.Padron WHERE EmpresaId = 3 AND Puesto = 'Stand #1'
    )
    BEGIN
        INSERT INTO dbo.Padron
            (Puesto, PisoId, PisoTexto, Nombre, MontoAlquiler,
             Situacion, Estado, EmpresaId, Metraje, FechaCreacion)
        VALUES
            ('Stand #1', 83, 'Sotano 1', 'LIBRE', 0,
             'LIBRE', 1, 3, 3.65, GETDATE());
        PRINT 'PASO 3 — Insertado: Stand #1 (Sotano 1, 3.65 m²)';
    END
    ELSE
        PRINT 'PASO 3 — Stand #1 ya existe, omitido.';

    IF NOT EXISTS (
        SELECT 1 FROM dbo.Padron WHERE EmpresaId = 3 AND Puesto = '309'
    )
    BEGIN
        INSERT INTO dbo.Padron
            (Puesto, PisoId, PisoTexto, Nombre, MontoAlquiler,
             Situacion, Estado, EmpresaId, Metraje, FechaCreacion)
        VALUES
            ('309', 86, 'Piso 3', 'LIBRE', 0,
             'LIBRE', 1, 3, 6.71, GETDATE());
        PRINT 'PASO 3 — Insertado: 309 (Piso 3, 6.71 m²)';
    END
    ELSE
        PRINT 'PASO 3 — 309 ya existe, omitido.';

    IF NOT EXISTS (
        SELECT 1 FROM dbo.Padron WHERE EmpresaId = 3 AND Puesto = '1404 cafeteria'
    )
    BEGIN
        INSERT INTO dbo.Padron
            (Puesto, PisoId, PisoTexto, Nombre, MontoAlquiler,
             Situacion, Estado, EmpresaId, Metraje, FechaCreacion)
        VALUES
            ('1404 cafeteria', 97, 'Piso 14', 'LIBRE', 0,
             'LIBRE', 1, 3, 40.75, GETDATE());
        PRINT 'PASO 3 — Insertado: 1404 cafeteria (Piso 14, 40.75 m²)';
    END
    ELSE
        PRINT 'PASO 3 — 1404 cafeteria ya existe, omitido.';

    -- ── VERIFICACIÓN ────────────────────────────────────────────
    PRINT '';
    PRINT '=== RESULTADO FINAL ===';

    SELECT Situacion,
           COUNT(*)            AS Total,
           COUNT(DISTINCT Puesto) AS Puestos
    FROM dbo.Padron
    WHERE EmpresaId = 3
    GROUP BY Situacion
    ORDER BY Total DESC;

    COMMIT TRANSACTION;
    PRINT '';
    PRINT '✔ Migración 009 completada exitosamente.';

END TRY
BEGIN CATCH
    ROLLBACK TRANSACTION;
    PRINT CONCAT('✘ ERROR — rollback ejecutado: ', ERROR_MESSAGE());
    THROW;
END CATCH;
GO

-- ============================================================
-- ROLLBACK MANUAL (descomentar y ejecutar solo si es necesario)
-- ============================================================
/*
BEGIN TRANSACTION;
BEGIN TRY

    -- 1. Restaurar Situacion original
    UPDATE p
    SET p.Situacion         = bak.Situacion,
        p.FechaModificacion = GETDATE()
    FROM dbo.Padron p
    JOIN dbo.Padron_Situacion_Bak20260628 bak ON bak.PadronId = p.PadronId
    WHERE p.EmpresaId = 3;

    PRINT CONCAT('Rollback — Situacion restaurada: ', @@ROWCOUNT, ' filas');

    -- 2. Eliminar los 3 inserts (solo si fueron creados por esta migración)
    DELETE FROM dbo.Padron
    WHERE EmpresaId = 3
      AND Puesto IN ('Stand #1', '309', '1404 cafeteria')
      AND CAST(FechaCreacion AS DATE) = '2026-06-28';

    PRINT CONCAT('Rollback — Inserts eliminados: ', @@ROWCOUNT, ' filas');

    -- 3. Eliminar tabla de backup
    DROP TABLE IF EXISTS dbo.Padron_Situacion_Bak20260628;

    COMMIT TRANSACTION;
    PRINT '✔ Rollback completado.';

END TRY
BEGIN CATCH
    ROLLBACK TRANSACTION;
    PRINT CONCAT('✘ ERROR en rollback: ', ERROR_MESSAGE());
    THROW;
END CATCH;
*/
