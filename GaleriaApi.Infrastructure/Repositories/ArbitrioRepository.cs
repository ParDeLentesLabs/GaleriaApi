using System.Data;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>
/// Arbitrios: factor con histórico, cálculo sobre el catálogo de tiendas y generación con foto.
///
/// Las tablas de histórico se crean al vuelo si faltan (ver migración 021), igual que PagoCuota:
/// así el despliegue en cualquier entorno no depende de que alguien corra un script a mano.
/// </summary>
public sealed class ArbitrioRepository : BaseRepository, IArbitrioRepository
{
    // Largos de las columnas donde se escribe. Movimiento.Piso es nvarchar(10): un piso como
    // «Este es un piso 3» haría fallar toda la generación por truncamiento.
    private const int LargoPuestoCtaCte = 20;
    private const int LargoPisoCtaCte = 20;
    private const int LargoCodigoMovimiento = 20;
    private const int LargoPisoMovimiento = 10;
    private const int LargoCodigoDetalle = 20;
    private const int LargoPisoDetalle = 60;
    private const int LargoClienteDetalle = 150;
    private const int LargoUsuario = 100;

    private static volatile bool _esquemaListo;
    private static volatile bool _hayPagoCuota;
    private static readonly SemaphoreSlim CandadoEsquema = new(1, 1);

    public ArbitrioRepository(IConfiguration configuration) : base(configuration) { }

    // ── esquema ─────────────────────────────────────────────────────────────

    private const string SqlCrearFactor = """
        CREATE TABLE dbo.ArbitrioFactor (
            ArbitrioFactorId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ArbitrioFactor PRIMARY KEY,
            EmpresaId        int            NOT NULL,
            Valor            decimal(18,4)  NOT NULL CONSTRAINT CK_ArbitrioFactor_Valor CHECK (Valor > 0),
            Moneda           nvarchar(10)   NOT NULL CONSTRAINT DF_ArbitrioFactor_Moneda  DEFAULT 'SOLES',
            VigenteDesde     datetime2(0)   NOT NULL CONSTRAINT DF_ArbitrioFactor_Vigente DEFAULT SYSDATETIME(),
            Usuario          nvarchar(100)  NULL,
            Observacion      nvarchar(250)  NULL
        );
        """;

    private const string SqlCrearGeneracion = """
        CREATE TABLE dbo.ArbitrioGeneracion (
            ArbitrioGeneracionId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ArbitrioGeneracion PRIMARY KEY,
            EmpresaId        int            NOT NULL,
            Anno             smallint       NOT NULL,
            Mes              tinyint        NOT NULL,
            ArbitrioFactorId int            NULL,
            Factor           decimal(18,4)  NOT NULL,
            FechaEmision     date           NOT NULL,
            FechaVencimiento date           NOT NULL,
            TotalTiendas     int            NOT NULL,
            TotalMetros      decimal(18,2)  NOT NULL,
            TotalCalculado   decimal(18,2)  NOT NULL,
            TotalGenerado    decimal(18,2)  NOT NULL,
            TotalSinContrato decimal(18,2)  NOT NULL,
            Generadas        int            NOT NULL,
            YaGeneradas      int            NOT NULL,
            SinContrato      int            NOT NULL,
            SinMonto         int            NOT NULL,
            Excluidas        int            NOT NULL CONSTRAINT DF_ArbitrioGeneracion_Excluidas DEFAULT 0,
            Usuario          nvarchar(100)  NULL,
            FechaRegistro    datetime2(0)   NOT NULL CONSTRAINT DF_ArbitrioGeneracion_Fecha DEFAULT SYSDATETIME()
        );
        """;

    private const string SqlCrearDetalle = """
        CREATE TABLE dbo.ArbitrioGeneracionDetalle (
            ArbitrioGeneracionDetalleId bigint IDENTITY(1,1) NOT NULL,
            ArbitrioGeneracionId int            NOT NULL,
            EmpresaId            int            NOT NULL,
            Anno                 smallint       NOT NULL,
            Mes                  tinyint        NOT NULL,
            TiendaId             int            NOT NULL,
            Codigo               nvarchar(20)   NOT NULL,
            Piso                 nvarchar(60)   NULL,
            Reg                  int            NULL,
            Cliente              nvarchar(150)  NULL,
            Metraje              decimal(18,2)  NOT NULL,
            Factor               decimal(18,4)  NOT NULL,
            MontoCalculado       decimal(18,2)  NOT NULL,
            MontoFinal           decimal(18,2)  NOT NULL,
            Resultado            varchar(12)    NOT NULL,
            Recibo               nvarchar(10)   NULL,
            MovimientoId         int            NULL,
            CONSTRAINT PK_ArbitrioGeneracionDetalle PRIMARY KEY NONCLUSTERED (ArbitrioGeneracionDetalleId),
            CONSTRAINT FK_ArbitrioGeneracionDetalle_Generacion
                FOREIGN KEY (ArbitrioGeneracionId) REFERENCES dbo.ArbitrioGeneracion (ArbitrioGeneracionId)
        );
        """;

    // 022: las tablas creadas antes de poder desmarcar tiendas no tienen la columna.
    private const string SqlAgregarExcluidas = """
        IF COL_LENGTH('dbo.ArbitrioGeneracion', 'Excluidas') IS NULL
            ALTER TABLE dbo.ArbitrioGeneracion
                ADD Excluidas int NOT NULL CONSTRAINT DF_ArbitrioGeneracion_Excluidas DEFAULT 0;
        """;

    private static readonly (string Tabla, string Crear)[] Tablas =
    [
        ("dbo.ArbitrioFactor", SqlCrearFactor),
        ("dbo.ArbitrioGeneracion", SqlCrearGeneracion),
        ("dbo.ArbitrioGeneracionDetalle", SqlCrearDetalle),
    ];

    // Cada índice va en su propio comando: SQL Server compila el lote entero, y un lote que
    // crea la tabla y la usa en la misma pasada falla la segunda vez que se ejecuta.
    private static readonly (string Preferido, string? Alternativo)[] Indices =
    [
        ("""
         IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ArbitrioFactor_Vigente'
                                                    AND object_id = OBJECT_ID('dbo.ArbitrioFactor'))
             CREATE INDEX IX_ArbitrioFactor_Vigente
                 ON dbo.ArbitrioFactor (EmpresaId, VigenteDesde DESC, ArbitrioFactorId DESC);
         """, null),
        ("""
         IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ArbitrioGeneracion_Periodo'
                                                    AND object_id = OBJECT_ID('dbo.ArbitrioGeneracion'))
             CREATE INDEX IX_ArbitrioGeneracion_Periodo
                 ON dbo.ArbitrioGeneracion (EmpresaId, Anno, Mes, ArbitrioGeneracionId DESC);
         """, null),
        ("""
         IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'CIX_ArbitrioGeneracionDetalle_Periodo'
                                                    AND object_id = OBJECT_ID('dbo.ArbitrioGeneracionDetalle'))
             CREATE CLUSTERED INDEX CIX_ArbitrioGeneracionDetalle_Periodo
                 ON dbo.ArbitrioGeneracionDetalle (EmpresaId, Anno, Mes, ArbitrioGeneracionId)
                 WITH (DATA_COMPRESSION = PAGE);
         """,
         """
         IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'CIX_ArbitrioGeneracionDetalle_Periodo'
                                                    AND object_id = OBJECT_ID('dbo.ArbitrioGeneracionDetalle'))
             CREATE CLUSTERED INDEX CIX_ArbitrioGeneracionDetalle_Periodo
                 ON dbo.ArbitrioGeneracionDetalle (EmpresaId, Anno, Mes, ArbitrioGeneracionId);
         """),
        ("""
         IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ArbitrioGeneracionDetalle_Generacion'
                                                    AND object_id = OBJECT_ID('dbo.ArbitrioGeneracionDetalle'))
             CREATE INDEX IX_ArbitrioGeneracionDetalle_Generacion
                 ON dbo.ArbitrioGeneracionDetalle (ArbitrioGeneracionId)
                 WITH (DATA_COMPRESSION = PAGE);
         """,
         """
         IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ArbitrioGeneracionDetalle_Generacion'
                                                    AND object_id = OBJECT_ID('dbo.ArbitrioGeneracionDetalle'))
             CREATE INDEX IX_ArbitrioGeneracionDetalle_Generacion
                 ON dbo.ArbitrioGeneracionDetalle (ArbitrioGeneracionId);
         """),
    ];

    private static async Task AsegurarEsquemaAsync(SqlConnection conn, CancellationToken ct)
    {
        if (_esquemaListo) return;

        await CandadoEsquema.WaitAsync(ct);
        try
        {
            if (_esquemaListo) return;

            foreach (var (tabla, crear) in Tablas)
                if (!await ExisteTablaAsync(conn, null, tabla, ct))
                    await EjecutarEsquemaAsync(conn, crear, ct);

            await EjecutarEsquemaAsync(conn, SqlAgregarExcluidas, ct);

            foreach (var (preferido, alternativo) in Indices)
            {
                try
                {
                    await EjecutarEsquemaAsync(conn, preferido, ct);
                }
                catch (SqlException) when (alternativo is not null)
                {
                    // La compresión por página no está en todas las ediciones antiguas de SQL
                    // Server: sin ella el índice funciona igual, solo ocupa más.
                    await EjecutarEsquemaAsync(conn, alternativo, ct);
                }
            }

            _esquemaListo = true;
        }
        finally
        {
            CandadoEsquema.Release();
        }
    }

    private static async Task<bool> ExisteTablaAsync(
        SqlConnection conn, SqlTransaction? tx, string tabla, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(
            "SELECT CASE WHEN OBJECT_ID(@Tabla, 'U') IS NULL THEN 0 ELSE 1 END;", conn, tx);
        cmd.Parameters.AddWithValue("@Tabla", tabla);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1;
    }

    private static async Task EjecutarEsquemaAsync(SqlConnection conn, string sql, CancellationToken ct)
    {
        try
        {
            await using var cmd = new SqlCommand(sql, conn);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        // 2714: el objeto ya existe; 1913: el índice ya existe; 2705: la columna ya existe.
        // Pasa si dos instancias de la API crean el esquema a la vez, y no es un error.
        catch (SqlException ex) when (ex.Number is 2714 or 1913 or 2705)
        {
        }
    }

    private static async Task<bool> HayPagoCuotaAsync(SqlConnection conn, SqlTransaction? tx, CancellationToken ct)
    {
        // Solo se recuerda el «sí»: si la tabla aparece después (la crea Cobranza al primer
        // cobro), la siguiente consulta ya la usa.
        if (_hayPagoCuota) return true;
        _hayPagoCuota = await ExisteTablaAsync(conn, tx, "dbo.PagoCuota", ct);
        return _hayPagoCuota;
    }

    // ── factor ──────────────────────────────────────────────────────────────

    private const string ColumnasFactor =
        "ArbitrioFactorId, EmpresaId, Valor, VigenteDesde, ISNULL(Usuario, ''), Observacion";

    public async Task<ArbitrioFactor?> ObtenerFactorVigenteAsync(int empresaId, CancellationToken ct = default)
    {
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await AsegurarEsquemaAsync(conn, ct);
        return await LeerFactorVigenteAsync(conn, null, empresaId, ct);
    }

    public async Task<IReadOnlyList<ArbitrioFactor>> ListarFactoresAsync(
        int empresaId, int maximo, CancellationToken ct = default)
    {
        var sql = $"""
            SELECT TOP (@Maximo) {ColumnasFactor}
            FROM dbo.ArbitrioFactor
            WHERE EmpresaId = @EmpresaId
            ORDER BY VigenteDesde DESC, ArbitrioFactorId DESC;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await AsegurarEsquemaAsync(conn, ct);

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Maximo", maximo);

        var lista = new List<ArbitrioFactor>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lista.Add(LeerFactor(r));
        return lista;
    }

    public async Task<ArbitrioFactor> RegistrarFactorAsync(
        int empresaId, decimal valor, string usuario, string? observacion, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO dbo.ArbitrioFactor (EmpresaId, Valor, VigenteDesde, Usuario, Observacion)
            OUTPUT INSERTED.ArbitrioFactorId, INSERTED.EmpresaId, INSERTED.Valor, INSERTED.VigenteDesde,
                   ISNULL(INSERTED.Usuario, ''), INSERTED.Observacion
            VALUES (@EmpresaId, @Valor, SYSUTCDATETIME(), @Usuario, @Observacion);
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await AsegurarEsquemaAsync(conn, ct);

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        AgregarDecimal(cmd, "@Valor", valor, 4);
        cmd.Parameters.AddWithValue("@Usuario", (object?)Recortar(usuario, LargoUsuario) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Observacion", (object?)Recortar(observacion, 250) ?? DBNull.Value);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return LeerFactor(r);
    }

    private static async Task<ArbitrioFactor?> LeerFactorVigenteAsync(
        SqlConnection conn, SqlTransaction? tx, int empresaId, CancellationToken ct)
    {
        var sql = $"""
            SELECT TOP 1 {ColumnasFactor}
            FROM dbo.ArbitrioFactor
            WHERE EmpresaId = @EmpresaId
            ORDER BY VigenteDesde DESC, ArbitrioFactorId DESC;
            """;

        await using var cmd = new SqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? LeerFactor(r) : null;
    }

    private static ArbitrioFactor LeerFactor(SqlDataReader r) => new()
    {
        ArbitrioFactorId = r.GetInt32(0),
        EmpresaId        = r.GetInt32(1),
        Valor            = r.GetDecimal(2),
        VigenteDesde     = Utc(r.GetDateTime(3)),
        Usuario          = r.GetString(4),
        Observacion      = r.IsDBNull(5) ? null : r.GetString(5),
    };

    // ── tiendas del período ─────────────────────────────────────────────────

    public async Task<IReadOnlyList<ArbitrioTienda>> ObtenerTiendasAsync(
        int empresaId, int mes, int anno, CancellationToken ct = default)
    {
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await AsegurarEsquemaAsync(conn, ct);
        return await LeerTiendasAsync(conn, null, empresaId, mes, anno, ct);
    }

    /// <summary>
    /// Todas las tiendas activas del catálogo, con su contrato vigente si lo tienen. Los cargos,
    /// cuotas y generaciones del período se agregan una vez y se cruzan por tienda, en lugar de
    /// buscarlos tienda por tienda: con 250 tiendas la diferencia es de segundos.
    /// </summary>
    private static async Task<List<ArbitrioTienda>> LeerTiendasAsync(
        SqlConnection conn, SqlTransaction? tx, int empresaId, int mes, int anno, CancellationToken ct)
    {
        var pagos = await HayPagoCuotaAsync(conn, tx, ct)
            ? "SELECT pc.CuotaId, SUM(pc.Monto) AS Pagado FROM dbo.PagoCuota pc " +
              "WHERE pc.EmpresaId = @EmpresaId AND pc.Anulado = 0 GROUP BY pc.CuotaId"
            : "SELECT CAST(NULL AS int) AS CuotaId, CAST(0 AS decimal(18,2)) AS Pagado WHERE 1 = 0";

        var sql = $"""
            WITH Contrato AS (
                SELECT pa.TiendaId, NULLIF(pa.Reg, 0) AS Reg, pa.Metraje, pa.Nombre, pa.InquilinoId,
                       ROW_NUMBER() OVER (PARTITION BY pa.TiendaId ORDER BY pa.Reg DESC) AS Orden
                FROM dbo.PadronActivo pa
                WHERE pa.EmpresaId = @EmpresaId
                  AND pa.TiendaId IS NOT NULL
                  AND UPPER(LTRIM(RTRIM(ISNULL(pa.Situacion, '')))) = 'ACTUAL'
                  AND ISNULL(pa.Activo, '') <> 'N'
            ),
            Cargo AS (
                SELECT LTRIM(RTRIM(c.Puesto)) AS Puesto, c.MontoD, c.Recibo,
                       CAST(ISNULL(c.Estado, 0) AS int) AS Estado,
                       ROW_NUMBER() OVER (PARTITION BY LTRIM(RTRIM(c.Puesto)) ORDER BY c.CtaCteId DESC) AS Orden
                FROM dbo.CtaCte c
                WHERE c.EmpresaId = @EmpresaId
                  AND c.Anno = @Anno
                  AND TRY_CAST(c.Mes AS int) = @Mes
                  AND LTRIM(RTRIM(ISNULL(c.CConcepto, ''))) = @CodigoConcepto
                  AND UPPER(LTRIM(RTRIM(ISNULL(c.Concepto, '')))) <> 'ANULADO'
            ),
            Cuota AS (
                SELECT LTRIM(RTRIM(m.Codigo)) AS Codigo, m.MovimientoId,
                       CAST(ISNULL(m.Estado, 0) AS int) AS Estado,
                       ROW_NUMBER() OVER (PARTITION BY LTRIM(RTRIM(m.Codigo)) ORDER BY m.MovimientoId DESC) AS Orden
                FROM dbo.Movimiento m
                WHERE m.EmpresaId = @EmpresaId
                  AND m.Anno = @Anno
                  AND TRY_CAST(m.Mes AS int) = @Mes
                  AND m.Op = 'I'
                  AND m.Serie IS NULL
                  AND UPPER(LTRIM(RTRIM(ISNULL(m.Concepto, '')))) IN ('ARBITRIOS', 'ARBITRIO')
            ),
            Pagos AS ({pagos}),
            Guardado AS (
                -- Qué se decidió con cada tienda en el último guardado del período. Una tienda
                -- desmarcada sigue desmarcada en el siguiente guardado, o se le cobraría sin querer.
                SELECT d.TiendaId, d.Resultado,
                       ROW_NUMBER() OVER (PARTITION BY d.TiendaId ORDER BY d.ArbitrioGeneracionId DESC) AS Orden
                FROM dbo.ArbitrioGeneracionDetalle d
                WHERE d.EmpresaId = @EmpresaId
                  AND d.Anno = @Anno
                  AND d.Mes = @Mes
            ),
            Anterior AS (
                SELECT d.TiendaId, d.MontoFinal, d.Resultado,
                       ROW_NUMBER() OVER (PARTITION BY d.TiendaId ORDER BY d.ArbitrioGeneracionId DESC) AS Orden
                FROM dbo.ArbitrioGeneracionDetalle d
                WHERE d.EmpresaId = @EmpresaId
                  AND d.Anno = @AnnoAnterior
                  AND d.Mes = @MesAnterior
            ),
            AnteriorCtaCte AS (
                -- Antes de existir el histórico, el importe del mes anterior solo está en CtaCte.
                SELECT LTRIM(RTRIM(c.Puesto)) AS Puesto, c.MontoD,
                       ROW_NUMBER() OVER (PARTITION BY LTRIM(RTRIM(c.Puesto)) ORDER BY c.CtaCteId DESC) AS Orden
                FROM dbo.CtaCte c
                WHERE c.EmpresaId = @EmpresaId
                  AND c.Anno = @AnnoAnterior
                  AND TRY_CAST(c.Mes AS int) = @MesAnterior
                  AND LTRIM(RTRIM(ISNULL(c.CConcepto, ''))) = @CodigoConcepto
                  AND UPPER(LTRIM(RTRIM(ISNULL(c.Concepto, '')))) <> 'ANULADO'
            )
            SELECT
                t.TiendaId,
                LTRIM(RTRIM(t.Codigo)) AS Codigo,
                ISNULL(COALESCE(NULLIF(LTRIM(RTRIM(t.PisoTexto)), ''),
                                NULLIF(LTRIM(RTRIM(pi.Nombre)), ''),
                                CAST(pi.Numero AS nvarchar(20))), '') AS Piso,
                -- El metraje es el del catálogo de tiendas, y solo se cambia en su mantenimiento.
                -- El del contrato es una copia que no se actualiza al editar la tienda.
                CAST(ISNULL(t.Metraje, 0) AS decimal(18,2)) AS Metraje,
                k.Reg,
                ISNULL(COALESCE(NULLIF(LTRIM(RTRIM(i.Nombre)), ''),
                                NULLIF(LTRIM(RTRIM(k.Nombre)), '')), '') AS Cliente,
                CASE WHEN cg.Puesto IS NULL THEN 0 ELSE 1 END AS YaGenerada,
                CAST(ISNULL(cg.MontoD, 0) AS decimal(18,2)) AS MontoGenerado,
                ISNULL(cg.Recibo, '') AS ReciboGenerado,
                CAST(ISNULL(pg.Pagado, 0) AS decimal(18,2)) AS PagadoMes,
                CASE WHEN cu.Estado = 1 OR (cu.MovimientoId IS NULL AND cg.Estado = 1)
                     THEN 1 ELSE 0 END AS CobradaMes,
                -- Lo que de verdad se cargó manda sobre la foto del guardado.
                CAST(COALESCE(ac.MontoD, an.MontoFinal) AS decimal(18,2)) AS MontoMesAnterior,
                CASE WHEN gu.Resultado = @Excluida THEN 1 ELSE 0 END AS ExcluidaEnPeriodo,
                CASE WHEN an.Resultado = @Excluida THEN 1 ELSE 0 END AS ExcluidaMesAnterior
            FROM dbo.Tienda t
            LEFT JOIN dbo.Piso pi       ON pi.PisoId = t.PisoId
            LEFT JOIN Contrato k        ON k.TiendaId = t.TiendaId AND k.Orden = 1
            LEFT JOIN dbo.Inquilino i   ON i.InquilinoId = k.InquilinoId
            LEFT JOIN Cargo cg          ON cg.Puesto = LTRIM(RTRIM(t.Codigo)) AND cg.Orden = 1
            LEFT JOIN Cuota cu          ON cu.Codigo = LTRIM(RTRIM(t.Codigo)) AND cu.Orden = 1
                                       AND cg.Puesto IS NOT NULL
            LEFT JOIN Pagos pg          ON pg.CuotaId = cu.MovimientoId
            LEFT JOIN Anterior an       ON an.TiendaId = t.TiendaId AND an.Orden = 1
            LEFT JOIN AnteriorCtaCte ac ON ac.Puesto = LTRIM(RTRIM(t.Codigo)) AND ac.Orden = 1
            LEFT JOIN Guardado gu       ON gu.TiendaId = t.TiendaId AND gu.Orden = 1
            WHERE t.EmpresaId = @EmpresaId
              AND ISNULL(t.Activo, '') <> 'N'
            ORDER BY LTRIM(RTRIM(t.Codigo));
            """;

        await using var cmd = new SqlCommand(sql, conn, tx) { CommandTimeout = 60 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Mes", mes);
        cmd.Parameters.AddWithValue("@Anno", anno);
        cmd.Parameters.AddWithValue("@MesAnterior", mes == 1 ? 12 : mes - 1);
        cmd.Parameters.AddWithValue("@AnnoAnterior", mes == 1 ? anno - 1 : anno);
        cmd.Parameters.AddWithValue("@CodigoConcepto", Arbitrios.CodigoConcepto);
        cmd.Parameters.AddWithValue("@Excluida", Arbitrios.Resultados.Excluida);

        var lista = new List<ArbitrioTienda>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            lista.Add(new ArbitrioTienda
            {
                TiendaId         = r.GetInt32(0),
                Codigo           = r.GetString(1),
                Piso             = r.GetString(2),
                Metraje          = r.GetDecimal(3),
                Reg              = r.IsDBNull(4) ? null : r.GetInt32(4),
                Cliente          = r.GetString(5),
                YaGenerada       = r.GetInt32(6) == 1,
                MontoGenerado    = r.GetDecimal(7),
                ReciboGenerado   = r.GetString(8),
                PagadoMes        = r.GetDecimal(9),
                CobradaMes       = r.GetInt32(10) == 1,
                MontoMesAnterior = r.IsDBNull(11) ? null : r.GetDecimal(11),
                ExcluidaEnPeriodo   = r.GetInt32(12) == 1,
                ExcluidaMesAnterior = r.GetInt32(13) == 1,
            });
        }
        return lista;
    }

    // ── generación ──────────────────────────────────────────────────────────

    public async Task<ArbitrioGeneracionResultado> GenerarAsync(
        int empresaId, GenerarArbitriosRequest request, CancellationToken ct = default)
    {
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await AsegurarEsquemaAsync(conn, ct);

        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            // Dos personas generando el mismo período a la vez duplicarían las deudas: la
            // comprobación de «ya generada» y la inserción tienen que ir juntas.
            await TomarCandadoAsync(conn, tx, $"arbitrios:{empresaId}:{request.Anno}-{request.Mes}", ct);

            var factor = await LeerFactorVigenteAsync(conn, tx, empresaId, ct)
                ?? throw new InvalidOperationException(
                    "Todavía no hay un factor de arbitrios configurado: defínalo antes de generar.");

            var tiendas = await LeerTiendasAsync(conn, tx, empresaId, request.Mes, request.Anno, ct);
            var porTienda = tiendas.ToDictionary(t => t.TiendaId);

            var plan = Arbitrios.Planificar(
                tiendas.Select(t => new ArbitrioPlanEntrada(t.TiendaId, t.Metraje, t.TieneContrato, t.YaGenerada)),
                factor.Valor,
                request.Ajustes,
                request.Excluidas);

            // Un guardado sin cargos nuevos solo tiene sentido si desmarca a alguien que no lo
            // estaba: queda registrado a quién no se le cobra. Si no cambia nada, es ruido.
            var generadas = plan.Count(l => l.Resultado == Arbitrios.Resultados.Generada);
            var desmarcadasNuevas = plan.Count(l =>
                l.Resultado == Arbitrios.Resultados.Excluida && !porTienda[l.TiendaId].ExcluidaEnPeriodo);
            if (generadas == 0 && desmarcadasNuevas == 0)
                throw new InvalidOperationException(MotivoNadaQueGenerar(plan));

            // El número de cargo de CtaCte es un correlativo de la empresa que comparten
            // mantenimiento y servicios: se reserva bajo candado para no repetir números.
            var siguienteRecibo = 0;
            if (generadas > 0)
            {
                await TomarCandadoAsync(conn, tx, $"ctacte-recibo:{empresaId}", ct);
                siguienteRecibo = await SiguienteReciboAsync(conn, tx, empresaId, ct);
            }

            var desde = new DateTime(request.Anno, request.Mes, 1);
            var hasta = desde.AddMonths(1).AddDays(-1);

            var detalle = new List<ArbitrioGeneracionDetalle>(plan.Count);
            foreach (var linea in plan)
            {
                var tienda = porTienda[linea.TiendaId];
                string? recibo = null;
                int? movimientoId = null;

                if (linea.Resultado == Arbitrios.Resultados.Generada)
                {
                    recibo = siguienteRecibo.ToString().PadLeft(8, '0');
                    siguienteRecibo++;
                    await InsertarCargoAsync(conn, tx, empresaId, tienda, linea.MontoFinal, recibo, request, ct);
                    movimientoId = await InsertarCuotaAsync(
                        conn, tx, empresaId, tienda, linea.MontoFinal, request, desde, hasta, ct);
                }
                else if (linea.Resultado == Arbitrios.Resultados.YaGenerada)
                {
                    recibo = string.IsNullOrWhiteSpace(tienda.ReciboGenerado) ? null : tienda.ReciboGenerado;
                }

                detalle.Add(new ArbitrioGeneracionDetalle
                {
                    TiendaId       = tienda.TiendaId,
                    Codigo         = Recortar(tienda.Codigo, LargoCodigoDetalle) ?? string.Empty,
                    Piso           = Recortar(tienda.Piso, LargoPisoDetalle) ?? string.Empty,
                    Reg            = tienda.Reg,
                    Cliente        = Recortar(tienda.Cliente, LargoClienteDetalle) ?? string.Empty,
                    Metraje        = tienda.Metraje,
                    Factor         = factor.Valor,
                    MontoCalculado = linea.MontoCalculado,
                    // La que ya tenía el cargo figura con lo que de verdad se le cargó.
                    MontoFinal     = linea.Resultado == Arbitrios.Resultados.YaGenerada
                                         ? tienda.MontoGenerado
                                         : linea.MontoFinal,
                    Resultado      = linea.Resultado,
                    Recibo         = recibo,
                    MovimientoId   = movimientoId,
                });
            }

            var cabecera = new ArbitrioGeneracion
            {
                EmpresaId        = empresaId,
                Mes              = request.Mes,
                Anno             = request.Anno,
                ArbitrioFactorId = factor.ArbitrioFactorId,
                Factor           = factor.Valor,
                FechaEmision     = request.FechaEmision.Date,
                FechaVencimiento = request.FechaVencimiento.Date,
                TotalTiendas     = plan.Count,
                TotalMetros      = tiendas.Sum(t => t.Metraje),
                TotalCalculado   = plan.Sum(l => l.MontoCalculado),
                TotalGenerado    = plan.Where(l => l.Resultado == Arbitrios.Resultados.Generada).Sum(l => l.MontoFinal),
                TotalSinContrato = plan.Where(l => l.Resultado == Arbitrios.Resultados.SinContrato).Sum(l => l.MontoFinal),
                Generadas        = generadas,
                YaGeneradas      = plan.Count(l => l.Resultado == Arbitrios.Resultados.YaGenerada),
                SinContrato      = plan.Count(l => l.Resultado == Arbitrios.Resultados.SinContrato),
                SinMonto         = plan.Count(l => l.Resultado == Arbitrios.Resultados.SinMonto),
                Excluidas        = plan.Count(l => l.Resultado == Arbitrios.Resultados.Excluida),
                Usuario          = Recortar(request.Usuario, LargoUsuario) ?? string.Empty,
            };

            (cabecera.ArbitrioGeneracionId, cabecera.FechaRegistro) =
                await InsertarCabeceraAsync(conn, tx, cabecera, ct);
            await InsertarDetalleAsync(conn, tx, cabecera, detalle, ct);

            await tx.CommitAsync(ct);
            return new ArbitrioGeneracionResultado { Cabecera = cabecera, Detalle = detalle };
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private static string MotivoNadaQueGenerar(IReadOnlyList<ArbitrioPlanLinea> plan)
    {
        var conContrato = plan.Count(l => l.Resultado != Arbitrios.Resultados.SinContrato);
        if (conContrato == 0)
            return "Ninguna tienda tiene contrato activo: no hay a quién generarle arbitrios.";

        var yaGeneradas = plan.Count(l => l.Resultado == Arbitrios.Resultados.YaGenerada);
        if (yaGeneradas == conContrato)
            return $"Las {yaGeneradas} tiendas con contrato ya tienen los arbitrios de este período: " +
                   "no hay cargos nuevos que generar.";

        var sinMonto = plan.Count(l => l.Resultado == Arbitrios.Resultados.SinMonto);
        var excluidas = plan.Count(l => l.Resultado == Arbitrios.Resultados.Excluida);
        return $"No hay nada nuevo que guardar: {yaGeneradas} tienda(s) con contrato ya tienen el cargo, " +
               $"{excluidas} siguen desmarcadas como en el guardado anterior y {sinMonto} tienen importe cero.";
    }

    private static async Task TomarCandadoAsync(
        SqlConnection conn, SqlTransaction tx, string recurso, CancellationToken ct)
    {
        const string sql = """
            DECLARE @Resultado int;
            EXEC @Resultado = sp_getapplock @Resource = @Recurso, @LockMode = 'Exclusive',
                                            @LockOwner = 'Transaction', @LockTimeout = 20000;
            SELECT @Resultado;
            """;

        await using var cmd = new SqlCommand(sql, conn, tx) { CommandTimeout = 30 };
        cmd.Parameters.AddWithValue("@Recurso", recurso);
        if (Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) < 0)
            throw new InvalidOperationException(
                "Hay otra generación de arbitrios en curso para esta galería. Inténtelo de nuevo en unos segundos.");
    }

    private static async Task<int> SiguienteReciboAsync(
        SqlConnection conn, SqlTransaction tx, int empresaId, CancellationToken ct)
    {
        const string sql = """
            SELECT ISNULL(MAX(TRY_CAST(Recibo AS int)), 0) + 1
            FROM dbo.CtaCte
            WHERE EmpresaId = @EmpresaId
              AND TRY_CAST(Recibo AS int) IS NOT NULL;
            """;

        await using var cmd = new SqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    /// <summary>El cargo en la cuenta corriente, que es lo que leen los reportes heredados.</summary>
    private static async Task InsertarCargoAsync(
        SqlConnection conn, SqlTransaction tx, int empresaId, ArbitrioTienda tienda,
        decimal monto, string recibo, GenerarArbitriosRequest request, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO dbo.CtaCte
                (EmpresaId, Puesto, Fecha, Recibo, Concepto, CConcepto, Mes, Anno, Moneda,
                 MontoD, FechaVen, Grupo, Reg, Piso, Estado, FechaCreacion)
            VALUES
                (@EmpresaId, @Puesto, @Fecha, @Recibo, @Concepto, @CConcepto, @Mes, @Anno, 'MN',
                 @Monto, @FechaVen, @Grupo, @Reg, @Piso, 0, GETDATE());
            """;

        await using var cmd = new SqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Puesto", Recortar(tienda.Codigo, LargoPuestoCtaCte) ?? string.Empty);
        cmd.Parameters.AddWithValue("@Fecha", request.FechaEmision.Date);
        cmd.Parameters.AddWithValue("@Recibo", recibo);
        cmd.Parameters.AddWithValue("@Concepto", Arbitrios.Concepto);
        cmd.Parameters.AddWithValue("@CConcepto", Arbitrios.CodigoConcepto);
        cmd.Parameters.AddWithValue("@Mes", request.Mes.ToString());
        cmd.Parameters.AddWithValue("@Anno", request.Anno);
        AgregarDecimal(cmd, "@Monto", monto, 2);
        cmd.Parameters.AddWithValue("@FechaVen", request.FechaVencimiento.Date);
        cmd.Parameters.AddWithValue("@Grupo", Arbitrios.Grupo);
        cmd.Parameters.AddWithValue("@Reg", (object?)tienda.Reg ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Piso", (object?)Recortar(tienda.Piso, LargoPisoCtaCte) ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>La cuota cobrable: es la que ve Cobranza y la que lleva el detalle de pagos.</summary>
    private static async Task<int> InsertarCuotaAsync(
        SqlConnection conn, SqlTransaction tx, int empresaId, ArbitrioTienda tienda, decimal monto,
        GenerarArbitriosRequest request, DateTime desde, DateTime hasta, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO dbo.Movimiento
                (EmpresaId, Op, Concepto, Codigo, Reg, Piso, Fecha, FechaVen1, FInicio, FFinal,
                 MontoS, MontoD, Moneda, Grupo, Mes, Anno, Estado, FechaCreacion)
            OUTPUT INSERTED.MovimientoId
            VALUES
                (@EmpresaId, 'I', @Concepto, @Codigo, @Reg, @Piso, @Fecha, @FechaVen, @Desde, @Hasta,
                 @Monto, NULL, 'SOLES', @Grupo, @Mes, @Anno, 0, GETDATE());
            """;

        await using var cmd = new SqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Concepto", Arbitrios.Concepto);
        cmd.Parameters.AddWithValue("@Codigo", Recortar(tienda.Codigo, LargoCodigoMovimiento) ?? string.Empty);
        cmd.Parameters.AddWithValue("@Reg", (object?)tienda.Reg ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Piso", (object?)Recortar(tienda.Piso, LargoPisoMovimiento) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Fecha", request.FechaEmision.Date);
        cmd.Parameters.AddWithValue("@FechaVen", request.FechaVencimiento.Date);
        // El período de la cuota es el mes del arbitrio, no la fecha de emisión: así Cobranza
        // la muestra en su mes aunque el recibo se emita otro día.
        cmd.Parameters.AddWithValue("@Desde", desde);
        cmd.Parameters.AddWithValue("@Hasta", hasta);
        AgregarDecimal(cmd, "@Monto", monto, 2);
        cmd.Parameters.AddWithValue("@Grupo", Arbitrios.Grupo);
        cmd.Parameters.AddWithValue("@Mes", request.Mes.ToString());
        cmd.Parameters.AddWithValue("@Anno", request.Anno);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    private static async Task<(int Id, DateTime FechaRegistro)> InsertarCabeceraAsync(
        SqlConnection conn, SqlTransaction tx, ArbitrioGeneracion g, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO dbo.ArbitrioGeneracion
                (EmpresaId, Anno, Mes, ArbitrioFactorId, Factor, FechaEmision, FechaVencimiento,
                 TotalTiendas, TotalMetros, TotalCalculado, TotalGenerado, TotalSinContrato,
                 Generadas, YaGeneradas, SinContrato, SinMonto, Excluidas, Usuario, FechaRegistro)
            OUTPUT INSERTED.ArbitrioGeneracionId, INSERTED.FechaRegistro
            VALUES
                (@EmpresaId, @Anno, @Mes, @ArbitrioFactorId, @Factor, @FechaEmision, @FechaVencimiento,
                 @TotalTiendas, @TotalMetros, @TotalCalculado, @TotalGenerado, @TotalSinContrato,
                 @Generadas, @YaGeneradas, @SinContrato, @SinMonto, @Excluidas, @Usuario, SYSUTCDATETIME());
            """;

        await using var cmd = new SqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("@EmpresaId", g.EmpresaId);
        cmd.Parameters.AddWithValue("@Anno", (short)g.Anno);
        cmd.Parameters.AddWithValue("@Mes", (byte)g.Mes);
        cmd.Parameters.AddWithValue("@ArbitrioFactorId", (object?)g.ArbitrioFactorId ?? DBNull.Value);
        AgregarDecimal(cmd, "@Factor", g.Factor, 4);
        cmd.Parameters.AddWithValue("@FechaEmision", g.FechaEmision.Date);
        cmd.Parameters.AddWithValue("@FechaVencimiento", g.FechaVencimiento.Date);
        cmd.Parameters.AddWithValue("@TotalTiendas", g.TotalTiendas);
        AgregarDecimal(cmd, "@TotalMetros", g.TotalMetros, 2);
        AgregarDecimal(cmd, "@TotalCalculado", g.TotalCalculado, 2);
        AgregarDecimal(cmd, "@TotalGenerado", g.TotalGenerado, 2);
        AgregarDecimal(cmd, "@TotalSinContrato", g.TotalSinContrato, 2);
        cmd.Parameters.AddWithValue("@Generadas", g.Generadas);
        cmd.Parameters.AddWithValue("@YaGeneradas", g.YaGeneradas);
        cmd.Parameters.AddWithValue("@SinContrato", g.SinContrato);
        cmd.Parameters.AddWithValue("@SinMonto", g.SinMonto);
        cmd.Parameters.AddWithValue("@Excluidas", g.Excluidas);
        cmd.Parameters.AddWithValue("@Usuario", string.IsNullOrEmpty(g.Usuario) ? DBNull.Value : g.Usuario);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return (r.GetInt32(0), Utc(r.GetDateTime(1)));
    }

    /// <summary>
    /// La foto de todas las tiendas va en una sola copia masiva: fila a fila serían más de
    /// 250 viajes a la base dentro de la transacción.
    /// </summary>
    private static async Task InsertarDetalleAsync(
        SqlConnection conn, SqlTransaction tx, ArbitrioGeneracion cabecera,
        IReadOnlyList<ArbitrioGeneracionDetalle> detalle, CancellationToken ct)
    {
        var tabla = new DataTable();
        tabla.Columns.Add("ArbitrioGeneracionId", typeof(int));
        tabla.Columns.Add("EmpresaId", typeof(int));
        tabla.Columns.Add("Anno", typeof(short));
        tabla.Columns.Add("Mes", typeof(byte));
        tabla.Columns.Add("TiendaId", typeof(int));
        tabla.Columns.Add("Codigo", typeof(string));
        tabla.Columns.Add("Piso", typeof(string));
        tabla.Columns.Add("Reg", typeof(int));
        tabla.Columns.Add("Cliente", typeof(string));
        tabla.Columns.Add("Metraje", typeof(decimal));
        tabla.Columns.Add("Factor", typeof(decimal));
        tabla.Columns.Add("MontoCalculado", typeof(decimal));
        tabla.Columns.Add("MontoFinal", typeof(decimal));
        tabla.Columns.Add("Resultado", typeof(string));
        tabla.Columns.Add("Recibo", typeof(string));
        tabla.Columns.Add("MovimientoId", typeof(int));

        foreach (var d in detalle)
        {
            tabla.Rows.Add(
                cabecera.ArbitrioGeneracionId,
                cabecera.EmpresaId,
                (short)cabecera.Anno,
                (byte)cabecera.Mes,
                d.TiendaId,
                d.Codigo,
                string.IsNullOrWhiteSpace(d.Piso) ? DBNull.Value : d.Piso,
                d.Reg.HasValue ? d.Reg.Value : DBNull.Value,
                string.IsNullOrWhiteSpace(d.Cliente) ? DBNull.Value : d.Cliente,
                d.Metraje,
                d.Factor,
                d.MontoCalculado,
                d.MontoFinal,
                d.Resultado,
                string.IsNullOrWhiteSpace(d.Recibo) ? DBNull.Value : d.Recibo,
                d.MovimientoId.HasValue ? d.MovimientoId.Value : DBNull.Value);
        }

        using var copia = new SqlBulkCopy(conn, SqlBulkCopyOptions.CheckConstraints, tx)
        {
            DestinationTableName = "dbo.ArbitrioGeneracionDetalle",
            BatchSize = 1000,
        };
        foreach (DataColumn columna in tabla.Columns)
            copia.ColumnMappings.Add(columna.ColumnName, columna.ColumnName);

        await copia.WriteToServerAsync(tabla, ct);
    }

    // ── histórico de generaciones ───────────────────────────────────────────

    private const string ColumnasCabecera = """
        ArbitrioGeneracionId, EmpresaId, Mes, Anno, ArbitrioFactorId, Factor, FechaEmision, FechaVencimiento,
        TotalTiendas, TotalMetros, TotalCalculado, TotalGenerado, TotalSinContrato,
        Generadas, YaGeneradas, SinContrato, SinMonto, Excluidas, ISNULL(Usuario, ''), FechaRegistro
        """;

    public async Task<IReadOnlyList<ArbitrioGeneracion>> ListarGeneracionesAsync(
        int empresaId, int? anno, int maximo, CancellationToken ct = default)
    {
        var sql = $"""
            SELECT TOP (@Maximo) {ColumnasCabecera}
            FROM dbo.ArbitrioGeneracion
            WHERE EmpresaId = @EmpresaId
              AND (@Anno IS NULL OR Anno = @Anno)
            ORDER BY ArbitrioGeneracionId DESC;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await AsegurarEsquemaAsync(conn, ct);

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Maximo", maximo);
        cmd.Parameters.AddWithValue("@Anno", anno.HasValue ? anno.Value : DBNull.Value);

        var lista = new List<ArbitrioGeneracion>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lista.Add(LeerCabecera(r));
        return lista;
    }

    public async Task<ArbitrioGeneracionResultado?> ObtenerGeneracionAsync(
        int empresaId, int generacionId, CancellationToken ct = default)
    {
        var sql = $"""
            SELECT {ColumnasCabecera}
            FROM dbo.ArbitrioGeneracion
            WHERE EmpresaId = @EmpresaId AND ArbitrioGeneracionId = @Id;

            SELECT TiendaId, Codigo, ISNULL(Piso, ''), Reg, ISNULL(Cliente, ''), Metraje, Factor,
                   MontoCalculado, MontoFinal, Resultado, Recibo, MovimientoId
            FROM dbo.ArbitrioGeneracionDetalle
            WHERE EmpresaId = @EmpresaId AND ArbitrioGeneracionId = @Id
            ORDER BY Codigo;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await AsegurarEsquemaAsync(conn, ct);

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Id", generacionId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;

        var resultado = new ArbitrioGeneracionResultado { Cabecera = LeerCabecera(r) };

        await r.NextResultAsync(ct);
        while (await r.ReadAsync(ct))
        {
            resultado.Detalle.Add(new ArbitrioGeneracionDetalle
            {
                TiendaId       = r.GetInt32(0),
                Codigo         = r.GetString(1),
                Piso           = r.GetString(2),
                Reg            = r.IsDBNull(3) ? null : r.GetInt32(3),
                Cliente        = r.GetString(4),
                Metraje        = r.GetDecimal(5),
                Factor         = r.GetDecimal(6),
                MontoCalculado = r.GetDecimal(7),
                MontoFinal     = r.GetDecimal(8),
                Resultado      = r.GetString(9),
                Recibo         = r.IsDBNull(10) ? null : r.GetString(10),
                MovimientoId   = r.IsDBNull(11) ? null : r.GetInt32(11),
            });
        }
        return resultado;
    }

    private static ArbitrioGeneracion LeerCabecera(SqlDataReader r) => new()
    {
        ArbitrioGeneracionId = r.GetInt32(0),
        EmpresaId            = r.GetInt32(1),
        Mes                  = r.GetByte(2),
        Anno                 = r.GetInt16(3),
        ArbitrioFactorId     = r.IsDBNull(4) ? null : r.GetInt32(4),
        Factor               = r.GetDecimal(5),
        FechaEmision         = r.GetDateTime(6),
        FechaVencimiento     = r.GetDateTime(7),
        TotalTiendas         = r.GetInt32(8),
        TotalMetros          = r.GetDecimal(9),
        TotalCalculado       = r.GetDecimal(10),
        TotalGenerado        = r.GetDecimal(11),
        TotalSinContrato     = r.GetDecimal(12),
        Generadas            = r.GetInt32(13),
        YaGeneradas          = r.GetInt32(14),
        SinContrato          = r.GetInt32(15),
        SinMonto             = r.GetInt32(16),
        Excluidas            = r.GetInt32(17),
        Usuario              = r.GetString(18),
        FechaRegistro        = Utc(r.GetDateTime(19)),
    };

    // ── utilidades ──────────────────────────────────────────────────────────

    // El factor y los guardados se fechan en UTC. Sin marcarlos, el JSON sale sin «Z» y el
    // navegador los muestra como hora local: en Lima, cinco horas adelantados.
    private static DateTime Utc(DateTime valor) => DateTime.SpecifyKind(valor, DateTimeKind.Utc);

    private static string? Recortar(string? valor, int largo)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpio = valor.Trim();
        return limpio.Length <= largo ? limpio : limpio[..largo];
    }

    private static void AgregarDecimal(SqlCommand cmd, string nombre, decimal valor, byte escala)
    {
        cmd.Parameters.Add(new SqlParameter(nombre, SqlDbType.Decimal)
        {
            Precision = 18,
            Scale = escala,
            Value = valor,
        });
    }
}
