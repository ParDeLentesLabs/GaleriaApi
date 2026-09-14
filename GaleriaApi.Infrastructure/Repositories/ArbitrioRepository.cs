using System.Data;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>
/// Arbitrios: factor con histórico, cálculo sobre el catálogo de tiendas y guardados con foto.
///
/// El arbitrio lo paga la administración, no el inquilino: guardar solo registra la foto del
/// período en ArbitrioGeneracion y ArbitrioGeneracionDetalle. No escribe en CtaCte ni crea cuotas
/// que Cobranza le pediría a nadie. El último guardado de un período es el vigente.
///
/// Las tablas se crean al vuelo si faltan (ver migraciones 021 y 022), igual que PagoCuota: así el
/// despliegue en cualquier entorno no depende de que alguien corra un script a mano.
/// </summary>
public sealed class ArbitrioRepository : BaseRepository, IArbitrioRepository
{
    private const int LargoCodigoDetalle = 20;
    private const int LargoPisoDetalle = 60;
    private const int LargoClienteDetalle = 150;
    private const int LargoUsuario = 100;

    private static volatile bool _esquemaListo;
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
            Redondeo         bit            NOT NULL CONSTRAINT DF_ArbitrioGeneracion_Redondeo DEFAULT 0,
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

    // 023: si el guardado se hizo en soles enteros («Redondear»).
    private const string SqlAgregarRedondeo = """
        IF COL_LENGTH('dbo.ArbitrioGeneracion', 'Redondeo') IS NULL
            ALTER TABLE dbo.ArbitrioGeneracion
                ADD Redondeo bit NOT NULL CONSTRAINT DF_ArbitrioGeneracion_Redondeo DEFAULT 0;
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
            await EjecutarEsquemaAsync(conn, SqlAgregarRedondeo, ct);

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

    public async Task<ArbitrioGeneracion?> ObtenerUltimoGuardadoAsync(
        int empresaId, int mes, int anno, CancellationToken ct = default)
    {
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await AsegurarEsquemaAsync(conn, ct);
        return await LeerUltimoGuardadoAsync(conn, null, empresaId, mes, anno, ct);
    }

    public async Task<bool?> ObtenerUltimoRedondeoAsync(int empresaId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT TOP 1 Redondeo
            FROM dbo.ArbitrioGeneracion
            WHERE EmpresaId = @EmpresaId
            ORDER BY ArbitrioGeneracionId DESC;
            """;

        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await AsegurarEsquemaAsync(conn, ct);

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        var valor = await cmd.ExecuteScalarAsync(ct);
        return valor is null or DBNull ? null : Convert.ToBoolean(valor);
    }

    /// <summary>
    /// Todas las tiendas activas del catálogo, con su contrato vigente si lo tienen, y cómo
    /// quedaron en el último guardado del período y en el del mes anterior. Cada guardado tiene la
    /// foto completa, así que basta con el último de cada mes.
    /// </summary>
    private static async Task<List<ArbitrioTienda>> LeerTiendasAsync(
        SqlConnection conn, SqlTransaction? tx, int empresaId, int mes, int anno, CancellationToken ct)
    {
        const string sql = """
            WITH Contrato AS (
                SELECT pa.TiendaId, NULLIF(pa.Reg, 0) AS Reg, pa.Nombre, pa.InquilinoId,
                       ROW_NUMBER() OVER (PARTITION BY pa.TiendaId ORDER BY pa.Reg DESC) AS Orden
                FROM dbo.PadronActivo pa
                WHERE pa.EmpresaId = @EmpresaId
                  AND pa.TiendaId IS NOT NULL
                  AND UPPER(LTRIM(RTRIM(ISNULL(pa.Situacion, '')))) = 'ACTUAL'
                  AND ISNULL(pa.Activo, '') <> 'N'
            ),
            UltimoGuardado AS (
                SELECT TOP 1 g.ArbitrioGeneracionId
                FROM dbo.ArbitrioGeneracion g
                WHERE g.EmpresaId = @EmpresaId AND g.Anno = @Anno AND g.Mes = @Mes
                ORDER BY g.ArbitrioGeneracionId DESC
            ),
            Guardado AS (
                SELECT d.TiendaId, d.Resultado, d.MontoFinal
                FROM dbo.ArbitrioGeneracionDetalle d
                JOIN UltimoGuardado u ON u.ArbitrioGeneracionId = d.ArbitrioGeneracionId
                WHERE d.EmpresaId = @EmpresaId AND d.Anno = @Anno AND d.Mes = @Mes
            ),
            UltimoAnterior AS (
                SELECT TOP 1 g.ArbitrioGeneracionId
                FROM dbo.ArbitrioGeneracion g
                WHERE g.EmpresaId = @EmpresaId AND g.Anno = @AnnoAnterior AND g.Mes = @MesAnterior
                ORDER BY g.ArbitrioGeneracionId DESC
            ),
            Anterior AS (
                SELECT d.TiendaId, d.Resultado, d.MontoFinal
                FROM dbo.ArbitrioGeneracionDetalle d
                JOIN UltimoAnterior u ON u.ArbitrioGeneracionId = d.ArbitrioGeneracionId
                WHERE d.EmpresaId = @EmpresaId AND d.Anno = @AnnoAnterior AND d.Mes = @MesAnterior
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
                -- Solo informativo en la foto: el del contrato activo o, sin contrato, el del catálogo.
                COALESCE(k.Reg, NULLIF(t.Reg, 0)) AS Reg,
                -- Sin contrato, el nombre del catálogo solo sirve si no es el de relleno («Local 101»).
                ISNULL(COALESCE(NULLIF(LTRIM(RTRIM(i.Nombre)), ''),
                                NULLIF(LTRIM(RTRIM(k.Nombre)), ''),
                                CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(t.Nombre, '')))) IN ('', 'LIBRE')
                                       OR UPPER(LTRIM(RTRIM(t.Nombre))) = UPPER(LTRIM(RTRIM(t.Codigo)))
                                       OR UPPER(LTRIM(RTRIM(t.Nombre))) = 'LOCAL ' + UPPER(LTRIM(RTRIM(t.Codigo)))
                                     THEN NULL ELSE LTRIM(RTRIM(t.Nombre)) END), '') AS Cliente,
                CASE WHEN k.Reg IS NULL THEN 0 ELSE 1 END AS TieneContrato,
                -- El sistema anterior no registraba el arbitrio de las tiendas marcadas como libres.
                CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(t.TiendaLibre, '')))) IN ('S', 'SI') THEN 1 ELSE 0 END AS Libre,
                gu.Resultado  AS GuardadoResultado,
                gu.MontoFinal AS GuardadoMonto,
                an.MontoFinal AS MontoMesAnterior,
                CASE WHEN an.Resultado = @Excluida THEN 1 ELSE 0 END AS ExcluidaMesAnterior
            FROM dbo.Tienda t
            LEFT JOIN dbo.Piso pi     ON pi.PisoId = t.PisoId
            LEFT JOIN Contrato k      ON k.TiendaId = t.TiendaId AND k.Orden = 1
            LEFT JOIN dbo.Inquilino i ON i.InquilinoId = k.InquilinoId
            LEFT JOIN Guardado gu     ON gu.TiendaId = t.TiendaId
            LEFT JOIN Anterior an     ON an.TiendaId = t.TiendaId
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
        cmd.Parameters.AddWithValue("@Excluida", Arbitrios.Resultados.Excluida);

        var lista = new List<ArbitrioTienda>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            lista.Add(new ArbitrioTienda
            {
                TiendaId            = r.GetInt32(0),
                Codigo              = r.GetString(1),
                Piso                = r.GetString(2),
                Metraje             = r.GetDecimal(3),
                Reg                 = r.IsDBNull(4) ? null : r.GetInt32(4),
                Cliente             = r.GetString(5),
                TieneContrato       = r.GetInt32(6) == 1,
                Libre               = r.GetInt32(7) == 1,
                GuardadoResultado   = r.IsDBNull(8) ? null : r.GetString(8),
                GuardadoMonto       = r.IsDBNull(9) ? null : r.GetDecimal(9),
                MontoMesAnterior    = r.IsDBNull(10) ? null : r.GetDecimal(10),
                ExcluidaMesAnterior = r.GetInt32(11) == 1,
            });
        }
        return lista;
    }

    private static async Task<ArbitrioGeneracion?> LeerUltimoGuardadoAsync(
        SqlConnection conn, SqlTransaction? tx, int empresaId, int mes, int anno, CancellationToken ct)
    {
        var sql = $"""
            SELECT TOP 1 {ColumnasCabecera}
            FROM dbo.ArbitrioGeneracion
            WHERE EmpresaId = @EmpresaId AND Anno = @Anno AND Mes = @Mes
            ORDER BY ArbitrioGeneracionId DESC;
            """;

        await using var cmd = new SqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Anno", anno);
        cmd.Parameters.AddWithValue("@Mes", mes);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? LeerCabecera(r) : null;
    }

    /// <summary>Cómo quedó cada tienda en un guardado, para saber si el nuevo cambia algo.</summary>
    private static async Task<Dictionary<int, ArbitrioGuardado>> LeerFotoAsync(
        SqlConnection conn, SqlTransaction tx, int empresaId, int generacionId, CancellationToken ct)
    {
        const string sql = """
            SELECT TiendaId, Resultado, MontoFinal
            FROM dbo.ArbitrioGeneracionDetalle
            WHERE EmpresaId = @EmpresaId AND ArbitrioGeneracionId = @Id;
            """;

        await using var cmd = new SqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Id", generacionId);

        var foto = new Dictionary<int, ArbitrioGuardado>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            foto[r.GetInt32(0)] = new ArbitrioGuardado(r.GetString(1), r.GetDecimal(2));
        return foto;
    }

    // ── guardado ────────────────────────────────────────────────────────────

    public async Task<ArbitrioGeneracionResultado> GenerarAsync(
        int empresaId, GenerarArbitriosRequest request, CancellationToken ct = default)
    {
        await using var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await AsegurarEsquemaAsync(conn, ct);

        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            // Si dos personas guardan el mismo período a la vez, la segunda tiene que compararse con
            // lo que dejó la primera: la lectura del último guardado y el registro del nuevo van juntos.
            await TomarCandadoAsync(conn, tx, $"arbitrios:{empresaId}:{request.Anno}-{request.Mes}", ct);

            var factor = await LeerFactorVigenteAsync(conn, tx, empresaId, ct)
                ?? throw new InvalidOperationException(
                    "Todavía no hay un factor de arbitrios configurado: defínalo antes de guardar.");

            var tiendas = await LeerTiendasAsync(conn, tx, empresaId, request.Mes, request.Anno, ct);
            var porTienda = tiendas.ToDictionary(t => t.TiendaId);
            var ultimo = await LeerUltimoGuardadoAsync(conn, tx, empresaId, request.Mes, request.Anno, ct);

            var plan = Arbitrios.Planificar(
                tiendas.Select(t => new ArbitrioPlanEntrada(t.TiendaId, t.Metraje)),
                factor.Valor,
                request.Ajustes,
                request.Excluidas,
                request.Redondear);

            var registradas = plan.Where(l => l.Resultado == Arbitrios.Resultados.Generada).ToList();
            var periodo = Arbitrios.NombrePeriodo(request.Mes, request.Anno);

            if (ultimo is null)
            {
                if (registradas.Count == 0)
                    throw new InvalidOperationException(
                        $"No hay arbitrios que guardar en {periodo}: todas las tiendas están desmarcadas o con importe cero.");
            }
            else
            {
                var antes = await LeerFotoAsync(conn, tx, empresaId, ultimo.ArbitrioGeneracionId, ct);
                // Cambiar solo «Redondear» también cuenta: queda anotado en el historial.
                if (!Arbitrios.CambiaRespectoDe(plan, antes) && ultimo.Redondeo == request.Redondear)
                    throw new InvalidOperationException(
                        $"No hay cambios respecto del último guardado de {periodo}: no hace falta guardar otra vez.");
            }

            var detalle = plan.Select(linea =>
            {
                var tienda = porTienda[linea.TiendaId];
                return new ArbitrioGeneracionDetalle
                {
                    TiendaId       = tienda.TiendaId,
                    Codigo         = Recortar(tienda.Codigo, LargoCodigoDetalle) ?? string.Empty,
                    Piso           = Recortar(tienda.Piso, LargoPisoDetalle) ?? string.Empty,
                    Reg            = tienda.Reg,
                    Cliente        = Recortar(tienda.Cliente, LargoClienteDetalle) ?? string.Empty,
                    Metraje        = tienda.Metraje,
                    Factor         = factor.Valor,
                    MontoCalculado = linea.MontoCalculado,
                    MontoFinal     = linea.MontoFinal,
                    Resultado      = linea.Resultado,
                };
            }).ToList();

            var sinContrato = registradas.Where(l => !porTienda[l.TiendaId].TieneContrato).ToList();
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
                // Lo que la administración paga por las tiendas registradas y, de eso, lo de las
                // tiendas sin contrato.
                TotalGenerado    = registradas.Sum(l => l.MontoFinal),
                TotalSinContrato = sinContrato.Sum(l => l.MontoFinal),
                Generadas        = registradas.Count,
                YaGeneradas      = 0,
                SinContrato      = sinContrato.Count,
                SinMonto         = plan.Count(l => l.Resultado == Arbitrios.Resultados.SinMonto),
                Excluidas        = plan.Count(l => l.Resultado == Arbitrios.Resultados.Excluida),
                Redondeo         = request.Redondear,
                Usuario          = Recortar(request.Usuario, LargoUsuario) ?? string.Empty,
            };

            (cabecera.ArbitrioGeneracionId, cabecera.FechaRegistro) =
                await InsertarCabeceraAsync(conn, tx, cabecera, ct);
            await InsertarDetalleAsync(conn, tx, cabecera, detalle, ct);

            await tx.CommitAsync(ct);
            return new ArbitrioGeneracionResultado
            {
                Cabecera          = cabecera,
                Detalle           = detalle,
                ReemplazaAnterior = ultimo is not null,
            };
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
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
                "Otra persona está guardando los arbitrios de este período. Inténtelo de nuevo en unos segundos.");
    }

    private static async Task<(int Id, DateTime FechaRegistro)> InsertarCabeceraAsync(
        SqlConnection conn, SqlTransaction tx, ArbitrioGeneracion g, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO dbo.ArbitrioGeneracion
                (EmpresaId, Anno, Mes, ArbitrioFactorId, Factor, FechaEmision, FechaVencimiento,
                 TotalTiendas, TotalMetros, TotalCalculado, TotalGenerado, TotalSinContrato,
                 Generadas, YaGeneradas, SinContrato, SinMonto, Excluidas, Redondeo, Usuario, FechaRegistro)
            OUTPUT INSERTED.ArbitrioGeneracionId, INSERTED.FechaRegistro
            VALUES
                (@EmpresaId, @Anno, @Mes, @ArbitrioFactorId, @Factor, @FechaEmision, @FechaVencimiento,
                 @TotalTiendas, @TotalMetros, @TotalCalculado, @TotalGenerado, @TotalSinContrato,
                 @Generadas, @YaGeneradas, @SinContrato, @SinMonto, @Excluidas, @Redondeo, @Usuario, SYSUTCDATETIME());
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
        cmd.Parameters.AddWithValue("@Redondeo", g.Redondeo);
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

    // ── historial de guardados ──────────────────────────────────────────────

    private const string ColumnasCabecera = """
        ArbitrioGeneracionId, EmpresaId, Mes, Anno, ArbitrioFactorId, Factor, FechaEmision, FechaVencimiento,
        TotalTiendas, TotalMetros, TotalCalculado, TotalGenerado, TotalSinContrato,
        Generadas, YaGeneradas, SinContrato, SinMonto, Excluidas, ISNULL(Usuario, ''), FechaRegistro, Redondeo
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
        Redondeo             = r.GetBoolean(20),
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
