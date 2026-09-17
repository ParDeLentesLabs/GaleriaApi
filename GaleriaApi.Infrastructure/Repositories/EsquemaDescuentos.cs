using Microsoft.Data.SqlClient;

namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>
/// Crea al vuelo lo que necesitan los descuentos aplicados (migración 025): las columnas nuevas
/// de dbo.Descuento y la tabla dbo.DescuentoCuota. La usan Descuentos, el estado de cuenta y
/// la eliminación de recibos, así que cualquiera de ellos la deja lista.
/// </summary>
internal static class EsquemaDescuentos
{
    private static volatile bool _listo;
    private static readonly SemaphoreSlim Candado = new(1, 1);

    private const string SqlCrearDescuentoCuota = """
        CREATE TABLE dbo.DescuentoCuota (
            DescuentoCuotaId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_DescuentoCuota PRIMARY KEY,
            DescuentoId      int            NOT NULL
                CONSTRAINT FK_DescuentoCuota_Descuento REFERENCES dbo.Descuento (DescuentoId),
            EmpresaId        int            NOT NULL,
            CuotaId          int            NOT NULL,
            Mes              tinyint        NULL,
            Anno             smallint       NULL,
            MontoAntes       decimal(18,2)  NOT NULL,
            Descuento        decimal(18,2)  NOT NULL
                CONSTRAINT CK_DescuentoCuota_Descuento CHECK (Descuento > 0),
            CerroCuota       bit            NOT NULL CONSTRAINT DF_DescuentoCuota_CerroCuota DEFAULT 0,
            ReciboCierre     nvarchar(40)   NULL,
            Usuario          nvarchar(100)  NULL,
            FechaRegistro    datetime2(0)   NOT NULL CONSTRAINT DF_DescuentoCuota_Fecha DEFAULT SYSUTCDATETIME(),
            Anulado          bit            NOT NULL CONSTRAINT DF_DescuentoCuota_Anulado DEFAULT 0,
            FechaAnu         datetime2(0)   NULL,
            UsuarioAnu       nvarchar(100)  NULL
        );
        """;

    private static readonly string[] SqlColumnasDescuento =
    [
        "IF COL_LENGTH('dbo.Descuento', 'Aplicado') IS NULL ALTER TABLE dbo.Descuento ADD Aplicado bit NOT NULL CONSTRAINT DF_Descuento_Aplicado DEFAULT 0;",
        "IF COL_LENGTH('dbo.Descuento', 'Mes') IS NULL ALTER TABLE dbo.Descuento ADD Mes tinyint NULL;",
        "IF COL_LENGTH('dbo.Descuento', 'Anno') IS NULL ALTER TABLE dbo.Descuento ADD Anno smallint NULL;",
        "IF COL_LENGTH('dbo.Descuento', 'FechaAplicacion') IS NULL ALTER TABLE dbo.Descuento ADD FechaAplicacion datetime2(0) NULL;",
        "IF COL_LENGTH('dbo.Descuento', 'Usuario') IS NULL ALTER TABLE dbo.Descuento ADD Usuario nvarchar(100) NULL;",
    ];

    private static readonly string[] SqlIndices =
    [
        """
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_DescuentoCuota_Cuota'
                                                   AND object_id = OBJECT_ID('dbo.DescuentoCuota'))
            CREATE INDEX IX_DescuentoCuota_Cuota ON dbo.DescuentoCuota (EmpresaId, CuotaId, Anulado) INCLUDE (Descuento);
        """,
        """
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_DescuentoCuota_Descuento'
                                                   AND object_id = OBJECT_ID('dbo.DescuentoCuota'))
            CREATE INDEX IX_DescuentoCuota_Descuento ON dbo.DescuentoCuota (DescuentoId, Anulado);
        """,
        """
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Descuento_Reg'
                                                   AND object_id = OBJECT_ID('dbo.Descuento'))
            CREATE INDEX IX_Descuento_Reg ON dbo.Descuento (EmpresaId, Reg);
        """,
    ];

    /// <summary>Deja el esquema listo. Va fuera de cualquier transacción.</summary>
    public static async Task AsegurarAsync(SqlConnection conn, CancellationToken ct)
    {
        if (_listo) return;

        await Candado.WaitAsync(ct);
        try
        {
            if (_listo) return;

            // Las columnas van antes que la tabla hija, y cada sentencia en su propio lote: SQL
            // Server compila el lote entero y fallaría al ver columnas que todavía no existen.
            foreach (var sql in SqlColumnasDescuento)
                await EjecutarAsync(conn, sql, ct);

            if (!await ExisteTablaAsync(conn, "dbo.DescuentoCuota", ct))
                await EjecutarAsync(conn, SqlCrearDescuentoCuota, ct);

            foreach (var sql in SqlIndices)
                await EjecutarAsync(conn, sql, ct);

            _listo = true;
        }
        finally
        {
            Candado.Release();
        }
    }

    private static async Task<bool> ExisteTablaAsync(SqlConnection conn, string tabla, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(
            "SELECT CASE WHEN OBJECT_ID(@Tabla, 'U') IS NULL THEN 0 ELSE 1 END;", conn);
        cmd.Parameters.AddWithValue("@Tabla", tabla);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1;
    }

    private static async Task EjecutarAsync(SqlConnection conn, string sql, CancellationToken ct)
    {
        try
        {
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 60 };
            await cmd.ExecuteNonQueryAsync(ct);
        }
        // 2714: el objeto ya existe; 1913: el índice ya existe; 2705: la columna ya existe.
        // Pasa si dos instancias de la API crean el esquema a la vez, y no es un error.
        catch (SqlException ex) when (ex.Number is 2714 or 1913 or 2705)
        {
        }
    }
}
