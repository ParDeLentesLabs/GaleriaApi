/*
    024 — Energía eléctrica: lectura manual del medidor
    ------------------------------------------------------------------
    La pantalla «Cálculo de Consumo de Energía Eléctrica» sigue el ciclo del sistema anterior:
    1) se escribe la lectura del medidor en «Lect. Manual», 2) la L. Actual pasa a L. Anterior y
    3) la lectura manual pasa a L. Actual. FoxPro guardaba la lectura manual en padron.cargo_f; en la
    web Padron.CargoFijo es el cargo fijo del padrón, así que la lectura manual va en su propia
    columna. Queda en la tienda hasta convertirla, aunque se cierre la pantalla.

    El factor (soles por kW) y el redondeo se guardan en dbo.Constantes con las claves LUZ y
    LUZ_REDONDEAR, como consta.dbf; se crean al guardarlos por primera vez.

    Idempotente: la aplicación también agrega la columna al vuelo si falta.
*/

IF COL_LENGTH('dbo.Padron', 'LecturaManual') IS NULL
    ALTER TABLE dbo.Padron ADD LecturaManual decimal(10,2) NULL;
GO
