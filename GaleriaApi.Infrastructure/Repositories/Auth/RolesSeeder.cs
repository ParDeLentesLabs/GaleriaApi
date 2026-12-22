using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace GaleriaApi.Infrastructure.Repositories.Auth;

/// <summary>
/// Deja los cinco roles con los que opera la galeria y su reparto de modulos.
/// Se ejecuta al arrancar y es idempotente: crea lo que falta y nunca pisa una
/// matriz que se haya ajustado despues desde la pantalla de Accesos.
///
/// Equivale a Database/migrations/020_roles_operativos.sql, que queda como
/// referencia para aplicarlo a mano. Cualquier cambio va en los dos sitios.
/// </summary>
public sealed class RolesSeeder : BaseRepository
{
    private readonly ILogger<RolesSeeder> _logger;

    public RolesSeeder(IConfiguration configuration, ILogger<RolesSeeder> logger) : base(configuration)
    {
        _logger = logger;
    }

    /// <summary>
    /// Configuracion del sistema: solo el SuperAdmin la ve. La Eliminacion de Recibos
    /// Generados (17) no es configuracion: en FoxPro la usaba el nivel 1 para corregir lo
    /// generado por error, asi que la tiene AdminGaleria.
    /// </summary>
    private static readonly int[] ModulosDeSistema =
        [15, 11, 12, 16, 21, 14, 45, 46, 47, 4018];

    /// <summary>
    /// El operador, como el nivel 2 de FoxPro (menu444.mpr): padron, lectura manual de luz,
    /// cobros, egreso de caja, gastos, cta. cte., recibos de mantenimiento, detalle de
    /// ingresos y fechas de vencimiento. No anula recibos (en FoxPro solo el nivel 1).
    /// </summary>
    private static readonly int[] ModulosCobranzas =
        [5, 13, 18, 24, 30, 31, 32, 33, 35, 38, 3013, 4017];

    /// <summary>
    /// Impuestos, gastos y todos los reportes. El menu se arma desde las raices: Tipo de
    /// Cambio (19) necesita su padre Mantenimiento (5) para aparecer.
    /// </summary>
    private static readonly int[] ModulosContabilidad =
    [
        42, 4020, 4022, 4023, 4021, 4019,
        24, 32, 31, 29,
        5, 19,
        38, 4013, 4017, 39, 41, 3013, 4015, 4014, 40, 4016, 4026, 4027, 4024, 4025,
    ];

    public async Task SembrarAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var cn = CreateConnection();
            await cn.OpenAsync(cancellationToken);

            // Las columnas se agregan en comandos aparte: SQL Server compila el lote
            // entero y fallaria al referenciar una columna que aun no existe.
            await EjecutarAsync(cn, """
                IF COL_LENGTH('dbo.Roles', 'SoloLectura') IS NULL
                    ALTER TABLE dbo.Roles ADD SoloLectura BIT NOT NULL
                        CONSTRAINT DF_Roles_SoloLectura DEFAULT (0);
                """, cancellationToken);

            // Marca de "matriz ya repartida". Sin ella no habia forma de distinguir un rol
            // recien creado de uno que alguien dejo a medio configurar, y AdminGaleria se
            // quedaba con la matriz vieja de un solo modulo.
            await EjecutarAsync(cn, """
                IF COL_LENGTH('dbo.Roles', 'MatrizSembrada') IS NULL
                    ALTER TABLE dbo.Roles ADD MatrizSembrada BIT NOT NULL
                        CONSTRAINT DF_Roles_MatrizSembrada DEFAULT (0);
                """, cancellationToken);

            await EjecutarAsync(cn, """
                IF COL_LENGTH('dbo.Roles', 'IsSystemRole') IS NULL
                    ALTER TABLE dbo.Roles ADD IsSystemRole BIT NOT NULL
                        CONSTRAINT DF_Roles_IsSystemRole DEFAULT (0);
                """, cancellationToken);

            foreach (var (nombre, descripcion) in new[]
            {
                ("AdminGaleria",  "Toda la operacion de sus galerias, sin configuracion del sistema."),
                ("Cobranzas",     "Operador, como el nivel 2 de FoxPro: cobros, egresos y gastos de caja, padron, cta. cte. y lecturas de luz. No anula recibos."),
                ("Contabilidad",  "Impuestos, gastos y reportes."),
                ("Lector",        "Consulta y exportacion. No edita ni agrega."),
            })
            {
                await EjecutarAsync(cn, """
                    IF NOT EXISTS (SELECT 1 FROM dbo.Roles WHERE Name = @Nombre)
                        INSERT INTO dbo.Roles (Name, Description) VALUES (@Nombre, @Descripcion);
                    """, cancellationToken, ("@Nombre", nombre), ("@Descripcion", descripcion));
            }

            await EjecutarAsync(cn, """
                UPDATE dbo.Roles SET IsSystemRole = 1 WHERE Name = 'SuperAdmin';
                UPDATE dbo.Roles SET SoloLectura  = 1 WHERE Name = 'Lector';
                UPDATE dbo.Roles SET SoloLectura  = 0
                WHERE Name IN ('SuperAdmin', 'AdminGaleria', 'Cobranzas', 'Contabilidad');
                """, cancellationToken);

            await EjecutarAsync(cn, """
                IF COL_LENGTH('dbo.Roles', 'Activo') IS NULL
                    ALTER TABLE dbo.Roles ADD Activo BIT NOT NULL
                        CONSTRAINT DF_Roles_Activo DEFAULT (1);
                """, cancellationToken);

            // Los roles heredados se archivan, no se borran: hay usuarios colgando de
            // ellos y borrarlos los dejaria sin rol de un dia para otro. Archivados no
            // se pueden asignar a nadie mas, y quien ya los tiene sigue acotado por su
            // matriz de modulos y por el filtro de escritura.
            await EjecutarAsync(cn, """
                UPDATE dbo.Roles SET Activo = 0
                WHERE Name IN ('Admin', 'Manager', 'Owner', 'Tenant', 'Support',
                               'AdministradorGaleria', 'AdministradorTiendas',
                               'EncargadoAlquiler', 'Analista', 'Moderador');

                UPDATE dbo.Roles SET Activo = 1
                WHERE Name IN ('SuperAdmin', 'AdminGaleria', 'Cobranzas', 'Contabilidad', 'Lector');
                """, cancellationToken);

            await SembrarMatrizAsync(cn, "SuperAdmin", null, cancellationToken);
            await SembrarMatrizAsync(cn, "AdminGaleria", ModulosDeSistema, cancellationToken, excluir: true);
            await SembrarMatrizAsync(cn, "Lector", ModulosDeSistema, cancellationToken, excluir: true);
            await SembrarMatrizAsync(cn, "Cobranzas", ModulosCobranzas, cancellationToken);
            await SembrarMatrizAsync(cn, "Contabilidad", ModulosContabilidad, cancellationToken);

            await SembrarModuloHistorialAsync(cn, cancellationToken);
            await SembrarModuloCobrosAnulacionesAsync(cn, cancellationToken);
            await SembrarModuloDeudaCobranzaAsync(cn, cancellationToken);
        }
        catch (Exception ex)
        {
            // Nunca debe impedir que la API arranque.
            _logger.LogError(ex, "No se pudieron sembrar los roles operativos.");
        }
    }

    /// <summary>
    /// El modulo «Historial» (historial de un cliente o de una tienda): raiz directa del menu, con el mismo Id en todas las
    /// bases porque el controlador lo pide por Id (5013 Tiendas y 5014 Contratos son sus vecinos). Se crea una sola vez y,
    /// con el, se reparte a los roles que ya ven el padron (modulo 13); desde entonces manda la pantalla de Accesos: si un
    /// rol lo pierde, no se le vuelve a dar.
    ///
    /// Equivale a Database/migrations/038_modulo_historial.sql. Cualquier cambio va en los dos sitios.
    /// </summary>
    private static Task SembrarModuloHistorialAsync(SqlConnection cn, CancellationToken ct) => EjecutarAsync(cn, """
        IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE ModuloId = 5016 OR Url = N'/historial')
        BEGIN
            SET IDENTITY_INSERT dbo.Modulos ON;
            INSERT INTO dbo.Modulos (ModuloId, Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
            VALUES (5016, N'Historial', NULL, N'/historial', N'bi-clock-history', 5, 1, 1);
            SET IDENTITY_INSERT dbo.Modulos OFF;

            INSERT INTO dbo.RoleModulos (RoleId, ModuloId, PermiteVer, FechaAsignacion)
            SELECT DISTINCT rm.RoleId, 5016, 1, SYSUTCDATETIME()
            FROM dbo.RoleModulos rm
            WHERE rm.ModuloId = 13;
        END
        """, ct);

    /// <summary>
    /// El reporte «Cobros y Anulaciones» (lo cobrado en un periodo contra lo anulado, y que anulados volvieron a cobrarse): un
    /// modulo mas dentro de Reportes (38), con el mismo Id en todas las bases porque el controlador lo pide por Id. Se crea una
    /// sola vez y, con el, se reparte a los roles que ya ven «Recibos Anulados» (4016): es un reporte de auditoria y lo ve quien
    /// ya audita las anulaciones. Desde entonces manda la pantalla de Accesos.
    ///
    /// Equivale a Database/migrations/040_modulo_reporte_cobros_anulaciones.sql. Cualquier cambio va en los dos sitios.
    /// </summary>
    private static Task SembrarModuloCobrosAnulacionesAsync(SqlConnection cn, CancellationToken ct) => EjecutarAsync(cn, """
        IF NOT EXISTS (SELECT 1 FROM dbo.Modulos WHERE ModuloId = 4028 OR Url = N'/reportes/cobros-anulaciones')
        BEGIN
            SET IDENTITY_INSERT dbo.Modulos ON;
            INSERT INTO dbo.Modulos (ModuloId, Nombre, ParentModuloId, Url, Icono, Orden, IsClickable, Habilitado)
            VALUES (4028, N'Cobros y Anulaciones', 38, N'/reportes/cobros-anulaciones', N'bi-arrow-left-right', 14, 1, 1);
            SET IDENTITY_INSERT dbo.Modulos OFF;

            INSERT INTO dbo.RoleModulos (RoleId, ModuloId, PermiteVer, FechaAsignacion)
            SELECT DISTINCT rm.RoleId, 4028, 1, SYSUTCDATETIME()
            FROM dbo.RoleModulos rm
            WHERE rm.ModuloId = 4016;
        END
        """, ct);

    /// <summary>
    /// P-06/P-07 (10/12/2026): el reporte «Deuda y Cobranza por Mes» (lo generado contra lo cobrado por mes y concepto, y la
    /// cuota por cuota de una tienda), modulo 4029 dentro de Reportes (38). Se crea una sola vez y se reparte a los roles que
    /// ya ven «Acumulado de Ingresos» (4024). Desde entonces manda la pantalla de Accesos.
    ///
    /// Equivale a Database/migrations/049_modulo_reporte_deuda_cobranza.sql. Cualquier cambio va en los dos sitios.
    /// </summary>
    private static Task SembrarModuloDeudaCobranzaAsync(SqlConnection cn, CancellationToken ct) => EjecutarAsync(cn, """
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
        """, ct);

    /// <summary>
    /// Rellena la matriz de un rol solo si esta vacia. <paramref name="modulos"/> nulo
    /// significa todos; con <paramref name="excluir"/> la lista es lo que NO se asigna.
    /// </summary>
    private async Task SembrarMatrizAsync(
        SqlConnection cn, string rol, int[]? modulos, CancellationToken ct, bool excluir = false)
    {
        await using var cmdId = new SqlCommand("SELECT RoleId FROM dbo.Roles WHERE Name = @Nombre;", cn);
        cmdId.Parameters.AddWithValue("@Nombre", rol);
        var idObj = await cmdId.ExecuteScalarAsync(ct);
        if (idObj is null || idObj == DBNull.Value) return;
        var rolId = Convert.ToInt32(idObj);

        await using var cmdTiene = new SqlCommand(
            "SELECT MatrizSembrada FROM dbo.Roles WHERE RoleId = @RolId;", cn);
        cmdTiene.Parameters.AddWithValue("@RolId", rolId);
        var yaSembrada = await cmdTiene.ExecuteScalarAsync(ct);
        if (yaSembrada is bool b && b) return;

        // Se reparte de cero una sola vez; a partir de ahi manda la pantalla de Accesos.
        await using (var limpiar = new SqlCommand("DELETE FROM dbo.RoleModulos WHERE RoleId = @RolId;", cn))
        {
            limpiar.Parameters.AddWithValue("@RolId", rolId);
            await limpiar.ExecuteNonQueryAsync(ct);
        }

        var filtro = modulos is null
            ? string.Empty
            : $" WHERE m.ModuloId {(excluir ? "NOT IN" : "IN")} ({string.Join(',', modulos)})";

        await using var cmd = new SqlCommand($"""
            INSERT INTO dbo.RoleModulos (RoleId, ModuloId, PermiteVer, FechaAsignacion)
            SELECT @RolId, m.ModuloId, 1, SYSUTCDATETIME()
            FROM dbo.Modulos m{filtro};
            """, cn);
        cmd.Parameters.AddWithValue("@RolId", rolId);
        var filas = await cmd.ExecuteNonQueryAsync(ct);

        await using (var marcar = new SqlCommand(
            "UPDATE dbo.Roles SET MatrizSembrada = 1 WHERE RoleId = @RolId;", cn))
        {
            marcar.Parameters.AddWithValue("@RolId", rolId);
            await marcar.ExecuteNonQueryAsync(ct);
        }

        _logger.LogInformation("Matriz inicial del rol {Rol}: {Filas} modulo(s).", rol, filas);
    }

    private static async Task EjecutarAsync(
        SqlConnection cn, string sql, CancellationToken ct, params (string Nombre, object Valor)[] parametros)
    {
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nombre, valor) in parametros) cmd.Parameters.AddWithValue(nombre, valor);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
