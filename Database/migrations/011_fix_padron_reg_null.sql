-- Migration 011: Fix Padron rows with Reg = NULL
-- Reg is the cross-table contract key linking Padron <-> CtaCte <-> Movimiento <-> SituacionActual.
-- Records imported from FoxPro already have Reg; records created from the web UI since
-- the new system launched may have Reg = NULL. This migration assigns each NULL row the
-- next available Reg for that empresa so all cross-table JOINs work correctly.
--
-- Safe to run multiple times (WHERE Reg IS NULL ensures idempotency).
-- Run AFTER a backup.

BEGIN TRANSACTION;

-- Assign sequential Reg values to all Padron rows where Reg IS NULL,
-- starting from MAX(Reg) + 1 per empresa.
WITH Nulls AS (
    SELECT
        PadronId,
        EmpresaId,
        ROW_NUMBER() OVER (PARTITION BY EmpresaId ORDER BY PadronId) AS RowNum
    FROM dbo.Padron
    WHERE Reg IS NULL
),
MaxReg AS (
    SELECT EmpresaId, ISNULL(MAX(Reg), 0) AS MaxVal
    FROM dbo.Padron
    WHERE Reg IS NOT NULL
    GROUP BY EmpresaId
)
UPDATE p
SET p.Reg = mr.MaxVal + n.RowNum
FROM dbo.Padron p
JOIN Nulls n ON n.PadronId = p.PadronId
JOIN MaxReg mr ON mr.EmpresaId = p.EmpresaId;

-- Report how many rows were fixed
SELECT
    EmpresaId,
    COUNT(*) AS RowsFixed
FROM dbo.Padron
WHERE Reg IS NOT NULL
  AND PadronId IN (
      SELECT PadronId FROM dbo.Padron WHERE Reg IS NOT NULL
  )
GROUP BY EmpresaId;

COMMIT TRANSACTION;
