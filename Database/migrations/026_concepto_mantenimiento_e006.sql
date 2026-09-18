/*
    026 — Mantenimiento con E006, como FoxPro
    ------------------------------------------------------------------
    En PLAN_5 de FoxPro, E006 MANTENIMIENTO es un concepto de cobro (TC = 'E') y con él se
    generaron 14.007 cargos de mantenimiento; VA002 MANTENIMIENTO es un egreso (TC = 'S'). En la
    web los dos estaban como egreso y Gastos de Mantenimiento generaba con VA002.

    Desde ahora Gastos de Mantenimiento solo ofrece conceptos de cobro, así que E006 pasa a 'E'.
    Los meses ya generados con VA002 siguen contando como generados (la API trata E006 y VA002
    como el mismo cargo), así que no se cobran dos veces.

    Idempotente. También se puede hacer desde Egreso de Caja → Conceptos (Tipo: COBRO).
*/

UPDATE dbo.ConceptoEgreso
SET Tc = 'E'
WHERE LTRIM(RTRIM(Codigo)) = 'E006'
  AND UPPER(LTRIM(RTRIM(Grupo))) = 'MANTENIMIENTO'
  AND ISNULL(Tc, '') <> 'E';
GO
