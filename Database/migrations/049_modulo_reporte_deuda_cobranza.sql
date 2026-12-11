-- 049 · Módulo «Deuda y Cobranza por Mes» (P-06/P-07, 10/12/2026): lo generado contra lo cobrado por mes de la cuota y
-- concepto (alquiler, mantenimiento, seguridad, energía, agua…), lo que entró a caja en el mes por concepto, y con una tienda,
-- cuota por cuota con sus recibos y la fecha de cancelación (FoxPro rdeuda). Reporte dentro de Reportes (38): [Modulo(4029)].
--
-- La API lo hace sola al arrancar (RolesSeeder.SembrarModuloDeudaCobranzaAsync); este script es el equivalente para correrlo
-- a mano. Se crea una sola vez y se reparte a los roles que ya ven «Acumulado de Ingresos» (4024).
SET NOCOUNT ON;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE ModuloId = 4029 OR Url = N'/reportes/deuda-cobranza')
BEGIN
    SET IDENTITY_INSERT dbo.Modulos ON;
    INSERT INTO dbo.Modulos (ModuloId, Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
    VALUES (4029, N'Deuda y Cobranza por Mes', 38, N'/reportes/deuda-cobranza', N'bi-calendar3', 15, 1, 1);
    SET IDENTITY_INSERT dbo.Modulos OFF;

    INSERT INTO dbo.RoleModulos (RoleId, ModuloId, PermiteVer, FechaAsignacion)
    SELECT DISTINCT rm.RoleId, 4029, 1, SYSUTCDATETIME()
    FROM dbo.RoleModulos rm
    WHERE rm.ModuloId = 4024;
END
GO
