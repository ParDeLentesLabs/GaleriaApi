/*
    029 — E005 SEGURIDAD como concepto de cobro, como FoxPro
    ------------------------------------------------------------------
    En PLAN_5 de FoxPro, E005 SEGURIDAD es un concepto de cobro (TC = 'E') del grupo
    MANTENIMIENTO. En la web quedó migrado como egreso ('S') y del grupo ALQUILER, y por eso
    Deudas Varias no ofrecía ningún concepto: es el único cargo de cobro de FoxPro que no tiene
    pantalla propia (el alquiler, el agua, la energía, los arbitrios y el mantenimiento sí la
    tienen).

    En FoxPro nunca se usó (ninguna fila de CTA_CTE ni de MOVIM lleva E005), así que el cambio no
    mueve datos. Las cuentas de egreso siguen siendo las VA-..., JA..., V-... del catálogo.

    Idempotente. También se puede hacer desde Egreso de Caja → Conceptos (Tipo: COBRO).
*/

UPDATE dbo.ConceptoEgreso
SET Tc = 'E',
    Grupo = 'MANTENIMIENTO'
WHERE LTRIM(RTRIM(Codigo)) = 'E005'
  AND UPPER(LTRIM(RTRIM(Cuenta))) = 'SEGURIDAD'
  AND (ISNULL(Tc, '') <> 'E' OR UPPER(LTRIM(RTRIM(ISNULL(Grupo, '')))) <> 'MANTENIMIENTO');
GO
