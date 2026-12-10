using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class LocalComercialRepository : ILocalComercialRepository
{
    private readonly string _connectionString;

    public LocalComercialRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("La cadena de conexion 'DefaultConnection' no esta configurada.");
    }

    public async Task<IReadOnlyList<LocalComercial>> ListarPorEmpresaAsync(int empresaId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT t.TiendaId, t.EmpresaId, t.PisoId, COALESCE(t.PisoTexto, pe.Nombre) AS PisoTexto,
                   t.Codigo, t.Reg, t.Nombre,
                   t.Ruc, t.Dni, t.RepresentanteLegal, t.Telefono, t.Celular, t.Direccion,
                   t.Metraje, t.FechaInicio, t.FechaFin, t.PagoMensual, t.Moneda,
                   COALESCE(pad.Situacion, 'LIBRE') AS Situacion,
                   t.Activo, t.TiendaLibre, t.Upe, t.PartidaElectronica, t.CancelaAl, t.CancelaMa,
                   t.Orden, t.OrdenP, t.CreatedAt, CONVERT(bigint, t.RowVersion) AS Version
            FROM dbo.Tienda t
            LEFT JOIN dbo.Piso pe ON pe.PisoId = t.PisoId
            OUTER APPLY (
                SELECT TOP 1
                    CASE WHEN p.EstadoContrato = 'ACTIVO'
                              AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) = 'FUTURO' THEN 'FUTURO'
                         WHEN p.EstadoContrato = 'ACTIVO'  THEN 'ACTUAL'
                         WHEN p.EstadoContrato = 'VENCIDO' THEN 'VENCIDO'
                         ELSE 'LIBRE' END AS Situacion
                FROM dbo.Padron p
                WHERE p.TiendaId = t.TiendaId
                  AND p.BorradoLogico = 0
                  AND p.EstadoContrato IN ('ACTIVO', 'VENCIDO')
                ORDER BY CASE WHEN p.EstadoContrato = 'ACTIVO'
                               AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) <> 'FUTURO' THEN 0
                              WHEN p.EstadoContrato = 'ACTIVO' THEN 1
                              ELSE 2 END,
                         p.FechaFin DESC, p.PadronId DESC
            ) pad
            WHERE t.EmpresaId = @EmpresaId
            ORDER BY ISNULL(t.Orden, 9999), t.Codigo;
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        return await ReadListAsync(command, cancellationToken);
    }

    public async Task<IReadOnlyList<LocalComercial>> ListarPorPisoAsync(int empresaId, int pisoId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT t.TiendaId, t.EmpresaId, t.PisoId, COALESCE(t.PisoTexto, pe.Nombre) AS PisoTexto,
                   t.Codigo, t.Reg, t.Nombre,
                   t.Ruc, t.Dni, t.RepresentanteLegal, t.Telefono, t.Celular, t.Direccion,
                   t.Metraje, t.FechaInicio, t.FechaFin, t.PagoMensual, t.Moneda,
                   COALESCE(pad.Situacion, 'LIBRE') AS Situacion,
                   t.Activo, t.TiendaLibre, t.Upe, t.PartidaElectronica, t.CancelaAl, t.CancelaMa,
                   t.Orden, t.OrdenP, t.CreatedAt, CONVERT(bigint, t.RowVersion) AS Version
            FROM dbo.Tienda t
            LEFT JOIN dbo.Piso pe ON pe.PisoId = t.PisoId
            OUTER APPLY (
                SELECT TOP 1
                    CASE WHEN p.EstadoContrato = 'ACTIVO'
                              AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) = 'FUTURO' THEN 'FUTURO'
                         WHEN p.EstadoContrato = 'ACTIVO'  THEN 'ACTUAL'
                         WHEN p.EstadoContrato = 'VENCIDO' THEN 'VENCIDO'
                         ELSE 'LIBRE' END AS Situacion
                FROM dbo.Padron p
                WHERE p.TiendaId = t.TiendaId
                  AND p.BorradoLogico = 0
                  AND p.EstadoContrato IN ('ACTIVO', 'VENCIDO')
                ORDER BY CASE WHEN p.EstadoContrato = 'ACTIVO'
                               AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) <> 'FUTURO' THEN 0
                              WHEN p.EstadoContrato = 'ACTIVO' THEN 1
                              ELSE 2 END,
                         p.FechaFin DESC, p.PadronId DESC
            ) pad
            WHERE t.EmpresaId = @EmpresaId AND t.PisoId = @PisoId
            ORDER BY ISNULL(t.Orden, 9999), t.Codigo;
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@PisoId", pisoId);
        return await ReadListAsync(command, cancellationToken);
    }

    public async Task<LocalComercial?> ObtenerPorIdAsync(int tiendaId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT t.TiendaId, t.EmpresaId, t.PisoId, COALESCE(t.PisoTexto, pe.Nombre) AS PisoTexto,
                   t.Codigo, t.Reg, t.Nombre,
                   t.Ruc, t.Dni, t.RepresentanteLegal, t.Telefono, t.Celular, t.Direccion,
                   t.Metraje, t.FechaInicio, t.FechaFin, t.PagoMensual, t.Moneda,
                   COALESCE(pad.Situacion, 'LIBRE') AS Situacion,
                   t.Activo, t.TiendaLibre, t.Upe, t.PartidaElectronica, t.CancelaAl, t.CancelaMa,
                   t.Orden, t.OrdenP, t.CreatedAt, CONVERT(bigint, t.RowVersion) AS Version
            FROM dbo.Tienda t
            LEFT JOIN dbo.Piso pe ON pe.PisoId = t.PisoId
            OUTER APPLY (
                SELECT TOP 1
                    CASE WHEN p.EstadoContrato = 'ACTIVO'
                              AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) = 'FUTURO' THEN 'FUTURO'
                         WHEN p.EstadoContrato = 'ACTIVO'  THEN 'ACTUAL'
                         WHEN p.EstadoContrato = 'VENCIDO' THEN 'VENCIDO'
                         ELSE 'LIBRE' END AS Situacion
                FROM dbo.Padron p
                WHERE p.TiendaId = t.TiendaId
                  AND p.BorradoLogico = 0
                  AND p.EstadoContrato IN ('ACTIVO', 'VENCIDO')
                ORDER BY CASE WHEN p.EstadoContrato = 'ACTIVO'
                               AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) <> 'FUTURO' THEN 0
                              WHEN p.EstadoContrato = 'ACTIVO' THEN 1
                              ELSE 2 END,
                         p.FechaFin DESC, p.PadronId DESC
            ) pad
            WHERE t.TiendaId = @TiendaId;
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@TiendaId", tiendaId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (await reader.ReadAsync(cancellationToken))
            return MapRow(reader);

        return null;
    }

    public async Task<LocalComercial?> ObtenerPorCodigoAsync(int empresaId, string codigo, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT TOP 1 t.TiendaId, t.EmpresaId, t.PisoId, COALESCE(t.PisoTexto, pe.Nombre) AS PisoTexto,
                   t.Codigo, t.Reg, t.Nombre,
                   t.Ruc, t.Dni, t.RepresentanteLegal, t.Telefono, t.Celular, t.Direccion,
                   t.Metraje, t.FechaInicio, t.FechaFin, t.PagoMensual, t.Moneda,
                   COALESCE(pad.Situacion, 'LIBRE') AS Situacion,
                   t.Activo, t.TiendaLibre, t.Upe, t.PartidaElectronica, t.CancelaAl, t.CancelaMa,
                   t.Orden, t.OrdenP, t.CreatedAt, CONVERT(bigint, t.RowVersion) AS Version
            FROM dbo.Tienda t
            LEFT JOIN dbo.Piso pe ON pe.PisoId = t.PisoId
            OUTER APPLY (
                SELECT TOP 1
                    CASE WHEN p.EstadoContrato = 'ACTIVO'
                              AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) = 'FUTURO' THEN 'FUTURO'
                         WHEN p.EstadoContrato = 'ACTIVO'  THEN 'ACTUAL'
                         WHEN p.EstadoContrato = 'VENCIDO' THEN 'VENCIDO'
                         ELSE 'LIBRE' END AS Situacion
                FROM dbo.Padron p
                WHERE p.TiendaId = t.TiendaId
                  AND p.BorradoLogico = 0
                  AND p.EstadoContrato IN ('ACTIVO', 'VENCIDO')
                ORDER BY CASE WHEN p.EstadoContrato = 'ACTIVO'
                               AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) <> 'FUTURO' THEN 0
                              WHEN p.EstadoContrato = 'ACTIVO' THEN 1
                              ELSE 2 END,
                         p.FechaFin DESC, p.PadronId DESC
            ) pad
            WHERE t.EmpresaId = @EmpresaId AND t.Codigo = @Codigo;
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Codigo", codigo);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (await reader.ReadAsync(cancellationToken))
        {
            return MapRow(reader);
        }

        return null;
    }

    public async Task<int> CrearAsync(int empresaId, LocalComercial local, CancellationToken cancellationToken = default)
    {
        const string sql = """
            INSERT INTO dbo.Tienda
                (EmpresaId, PisoId, PisoTexto, Codigo, Reg, Nombre, Ruc, Dni,
                 RepresentanteLegal, Telefono, Celular, Direccion, Metraje,
                 FechaInicio, FechaFin, PagoMensual, Moneda, Situacion, Activo,
                 TiendaLibre, Upe, PartidaElectronica, CancelaAl, CancelaMa, Orden, OrdenP, CreatedAt)
            OUTPUT INSERTED.TiendaId
            VALUES
                (@EmpresaId, @PisoId, @PisoTexto, @Codigo, @Reg, @Nombre, @Ruc, @Dni,
                 @RepresentanteLegal, @Telefono, @Celular, @Direccion, @Metraje,
                 @FechaInicio, @FechaFin, @PagoMensual, @Moneda, @Situacion, @Activo,
                 @TiendaLibre, @Upe, @PartidaElectronica, @CancelaAl, @CancelaMa, @Orden, @OrdenP, @CreatedAt);
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        AddParameters(command, local);
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(result);
    }

    public async Task<bool> ActualizarAsync(int empresaId, int tiendaId, LocalComercial local, CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE dbo.Tienda
            SET PisoId    = @PisoId,    PisoTexto = @PisoTexto, Codigo = @Codigo,
                Reg       = ISNULL(@Reg, Reg),
                Nombre    = @Nombre,
                Ruc                = ISNULL(@Ruc,                Ruc),
                Dni                = ISNULL(@Dni,                Dni),
                RepresentanteLegal = ISNULL(@RepresentanteLegal, RepresentanteLegal),
                Telefono           = ISNULL(@Telefono,           Telefono),
                Celular            = ISNULL(@Celular,            Celular),
                Direccion          = ISNULL(@Direccion,          Direccion),
                TiendaLibre        = ISNULL(@TiendaLibre,        TiendaLibre),
                Metraje = @Metraje, FechaInicio = @FechaInicio, FechaFin = @FechaFin,
                PagoMensual = @PagoMensual, Moneda = @Moneda,
                Situacion = ISNULL(@Situacion, Situacion),
                Activo = @Activo, Upe = @Upe, PartidaElectronica = @PartidaElectronica,
                Orden     = ISNULL(@Orden,     Orden),
                OrdenP    = ISNULL(@OrdenP,    OrdenP),
                CancelaAl = ISNULL(@CancelaAl, CancelaAl),
                CancelaMa = ISNULL(@CancelaMa, CancelaMa)
            WHERE TiendaId = @TiendaId AND EmpresaId = @EmpresaId
              AND (@Version IS NULL OR CONVERT(bigint, RowVersion) = @Version);
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        AddParameters(command, local);
        command.Parameters.AddWithValue("@TiendaId", tiendaId);
        command.Parameters.AddWithValue("@Version", (object?)local.Version ?? DBNull.Value);
        var rows = await command.ExecuteNonQueryAsync(cancellationToken);
        if (rows == 0)
        {
            // S-32: ¿no existe, o la cambió otra persona?
            await ControlDeVersion.ComprobarAsync(
                connection, null, "Tienda", "TiendaId", tiendaId, empresaId, local.Version, "esta tienda", cancellationToken);
        }
        return rows > 0;
    }

    public async Task<bool> EliminarAsync(int empresaId, int tiendaId, CancellationToken cancellationToken = default)
    {
        const string sql = "DELETE FROM dbo.Tienda WHERE TiendaId = @TiendaId AND EmpresaId = @EmpresaId;";

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@TiendaId", tiendaId);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        var rows = await command.ExecuteNonQueryAsync(cancellationToken);
        return rows > 0;
    }

    public async Task<bool> ExisteCodigoAsync(int empresaId, string codigo, int? excludeId, CancellationToken cancellationToken = default)
    {
        const string sqlBase = "SELECT COUNT(1) FROM dbo.Tienda WHERE EmpresaId = @EmpresaId AND Codigo = @Codigo";
        var sql = excludeId.HasValue ? sqlBase + " AND TiendaId <> @ExcludeId;" : sqlBase + ";";

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Codigo", codigo);
        if (excludeId.HasValue)
            command.Parameters.AddWithValue("@ExcludeId", excludeId.Value);

        var count = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
        return count > 0;
    }

    private static async Task<IReadOnlyList<LocalComercial>> ReadListAsync(SqlCommand command, CancellationToken cancellationToken)
    {
        var list = new List<LocalComercial>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            list.Add(MapRow(reader));
        return list;
    }

    private static LocalComercial MapRow(SqlDataReader r) => new()
    {
        TiendaId = r.GetInt32(r.GetOrdinal("TiendaId")),
        EmpresaId = r.GetInt32(r.GetOrdinal("EmpresaId")),
        PisoId = r.IsDBNull(r.GetOrdinal("PisoId")) ? null : r.GetInt32(r.GetOrdinal("PisoId")),
        PisoTexto = r.IsDBNull(r.GetOrdinal("PisoTexto")) ? null : r.GetString(r.GetOrdinal("PisoTexto")),
        Codigo = r.GetString(r.GetOrdinal("Codigo")),
        Reg = r.IsDBNull(r.GetOrdinal("Reg")) ? null : r.GetInt32(r.GetOrdinal("Reg")),
        Nombre = r.IsDBNull(r.GetOrdinal("Nombre")) ? null : r.GetString(r.GetOrdinal("Nombre")),
        Ruc = r.IsDBNull(r.GetOrdinal("Ruc")) ? null : r.GetString(r.GetOrdinal("Ruc")),
        Dni = r.IsDBNull(r.GetOrdinal("Dni")) ? null : r.GetString(r.GetOrdinal("Dni")),
        RepresentanteLegal = r.IsDBNull(r.GetOrdinal("RepresentanteLegal")) ? null : r.GetString(r.GetOrdinal("RepresentanteLegal")),
        Telefono = r.IsDBNull(r.GetOrdinal("Telefono")) ? null : r.GetString(r.GetOrdinal("Telefono")),
        Celular = r.IsDBNull(r.GetOrdinal("Celular")) ? null : r.GetString(r.GetOrdinal("Celular")),
        Direccion = r.IsDBNull(r.GetOrdinal("Direccion")) ? null : r.GetString(r.GetOrdinal("Direccion")),
        Metraje = r.IsDBNull(r.GetOrdinal("Metraje")) ? null : r.GetDecimal(r.GetOrdinal("Metraje")),
        FechaInicio = r.IsDBNull(r.GetOrdinal("FechaInicio")) ? null : r.GetDateTime(r.GetOrdinal("FechaInicio")),
        FechaFin = r.IsDBNull(r.GetOrdinal("FechaFin")) ? null : r.GetDateTime(r.GetOrdinal("FechaFin")),
        PagoMensual = r.IsDBNull(r.GetOrdinal("PagoMensual")) ? null : r.GetDecimal(r.GetOrdinal("PagoMensual")),
        Moneda = r.IsDBNull(r.GetOrdinal("Moneda")) ? null : r.GetString(r.GetOrdinal("Moneda")),
        Situacion = r.IsDBNull(r.GetOrdinal("Situacion")) ? null : r.GetString(r.GetOrdinal("Situacion")),
        Activo = r.IsDBNull(r.GetOrdinal("Activo")) ? null : r.GetString(r.GetOrdinal("Activo")),
        TiendaLibre = r.IsDBNull(r.GetOrdinal("TiendaLibre")) ? null : r.GetString(r.GetOrdinal("TiendaLibre")),
        Upe = r.IsDBNull(r.GetOrdinal("Upe")) ? null : r.GetString(r.GetOrdinal("Upe")),
        PartidaElectronica = r.IsDBNull(r.GetOrdinal("PartidaElectronica")) ? null : r.GetString(r.GetOrdinal("PartidaElectronica")),
        CancelaAl = r.IsDBNull(r.GetOrdinal("CancelaAl")) ? null : r.GetString(r.GetOrdinal("CancelaAl")),
        CancelaMa = r.IsDBNull(r.GetOrdinal("CancelaMa")) ? null : r.GetString(r.GetOrdinal("CancelaMa")),
        Orden = r.IsDBNull(r.GetOrdinal("Orden")) ? null : r.GetInt32(r.GetOrdinal("Orden")),
        OrdenP = r.IsDBNull(r.GetOrdinal("OrdenP")) ? null : r.GetString(r.GetOrdinal("OrdenP")),
        CreatedAt = r.GetDateTime(r.GetOrdinal("CreatedAt")),
        Version = ControlDeVersion.Leer(r),
    };

    private static void AddParameters(SqlCommand command, LocalComercial local)
    {
        command.Parameters.AddWithValue("@EmpresaId", local.EmpresaId);
        command.Parameters.AddWithValue("@PisoId", (object?)local.PisoId ?? DBNull.Value);
        command.Parameters.AddWithValue("@PisoTexto", (object?)local.PisoTexto ?? DBNull.Value);
        command.Parameters.AddWithValue("@Codigo", local.Codigo);
        command.Parameters.AddWithValue("@Reg", (object?)local.Reg ?? DBNull.Value);
        command.Parameters.AddWithValue("@Nombre", (object?)local.Nombre ?? DBNull.Value);
        command.Parameters.AddWithValue("@Ruc", (object?)local.Ruc ?? DBNull.Value);
        command.Parameters.AddWithValue("@Dni", (object?)local.Dni ?? DBNull.Value);
        command.Parameters.AddWithValue("@RepresentanteLegal", (object?)local.RepresentanteLegal ?? DBNull.Value);
        command.Parameters.AddWithValue("@Telefono", (object?)local.Telefono ?? DBNull.Value);
        command.Parameters.AddWithValue("@Celular", (object?)local.Celular ?? DBNull.Value);
        command.Parameters.AddWithValue("@Direccion", (object?)local.Direccion ?? DBNull.Value);
        command.Parameters.AddWithValue("@Metraje", (object?)local.Metraje ?? DBNull.Value);
        command.Parameters.AddWithValue("@FechaInicio", (object?)local.FechaInicio ?? DBNull.Value);
        command.Parameters.AddWithValue("@FechaFin", (object?)local.FechaFin ?? DBNull.Value);
        command.Parameters.AddWithValue("@PagoMensual", (object?)local.PagoMensual ?? DBNull.Value);
        command.Parameters.AddWithValue("@Moneda", (object?)local.Moneda ?? DBNull.Value);
        command.Parameters.AddWithValue("@Situacion", (object?)local.Situacion ?? DBNull.Value);
        command.Parameters.AddWithValue("@Activo", (object?)local.Activo ?? DBNull.Value);
        command.Parameters.AddWithValue("@TiendaLibre", (object?)local.TiendaLibre ?? DBNull.Value);
        command.Parameters.AddWithValue("@Upe", (object?)local.Upe ?? DBNull.Value);
        command.Parameters.AddWithValue("@PartidaElectronica", (object?)local.PartidaElectronica ?? DBNull.Value);
        command.Parameters.AddWithValue("@CancelaAl", (object?)local.CancelaAl ?? DBNull.Value);
        command.Parameters.AddWithValue("@CancelaMa", (object?)local.CancelaMa ?? DBNull.Value);
        command.Parameters.AddWithValue("@Orden", (object?)local.Orden ?? DBNull.Value);
        command.Parameters.AddWithValue("@OrdenP", (object?)local.OrdenP ?? DBNull.Value);
        command.Parameters.AddWithValue("@CreatedAt", local.CreatedAt);
    }

    // ── Propietarios ──────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<LocalComercialPropietario>> ListarPropietariosAsync(int tiendaId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT PropietarioId, TiendaId, TipoPersona, RazonSocial, Ruc, Dni, RepresentanteLegal,
                   Telefono, Celular, Direccion, Orden, FechaCreacion
            FROM dbo.TiendaPropietarios
            WHERE TiendaId = @TiendaId
            ORDER BY Orden, PropietarioId;
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@TiendaId", tiendaId);

        var list = new List<LocalComercialPropietario>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            list.Add(MapPropietarioRow(reader));
        return list;
    }

    public async Task<LocalComercialPropietario?> ObtenerPropietarioAsync(int propietarioId, int tiendaId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT PropietarioId, TiendaId, TipoPersona, RazonSocial, Ruc, Dni, RepresentanteLegal,
                   Telefono, Celular, Direccion, Orden, FechaCreacion
            FROM dbo.TiendaPropietarios
            WHERE PropietarioId = @PropietarioId AND TiendaId = @TiendaId;
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@PropietarioId", propietarioId);
        command.Parameters.AddWithValue("@TiendaId", tiendaId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? MapPropietarioRow(reader) : null;
    }

    public async Task<int> AgregarPropietarioAsync(LocalComercialPropietario propietario, CancellationToken cancellationToken = default)
    {
        const string sql = """
            INSERT INTO dbo.TiendaPropietarios
                (TiendaId, TipoPersona, RazonSocial, Ruc, Dni, RepresentanteLegal, Telefono, Celular, Direccion, Orden, FechaCreacion)
            OUTPUT INSERTED.PropietarioId
            VALUES
                (@TiendaId, @TipoPersona, @RazonSocial, @Ruc, @Dni, @RepresentanteLegal, @Telefono, @Celular, @Direccion, @Orden, @FechaCreacion);
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        AddPropietarioParameters(command, propietario);
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(result);
    }

    public async Task<bool> ActualizarPropietarioAsync(LocalComercialPropietario propietario, CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE dbo.TiendaPropietarios
            SET TipoPersona = @TipoPersona, RazonSocial = @RazonSocial,
                Ruc = @Ruc, Dni = @Dni, RepresentanteLegal = @RepresentanteLegal,
                Telefono = @Telefono, Celular = @Celular, Direccion = @Direccion, Orden = @Orden
            WHERE PropietarioId = @PropietarioId AND TiendaId = @TiendaId;
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        AddPropietarioParameters(command, propietario);
        command.Parameters.AddWithValue("@PropietarioId", propietario.PropietarioId);
        var rows = await command.ExecuteNonQueryAsync(cancellationToken);
        return rows > 0;
    }

    public async Task<bool> EliminarPropietarioAsync(int propietarioId, int tiendaId, CancellationToken cancellationToken = default)
    {
        const string sql = "DELETE FROM dbo.TiendaPropietarios WHERE PropietarioId = @PropietarioId AND TiendaId = @TiendaId;";

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@PropietarioId", propietarioId);
        command.Parameters.AddWithValue("@TiendaId", tiendaId);
        var rows = await command.ExecuteNonQueryAsync(cancellationToken);
        return rows > 0;
    }

    private static LocalComercialPropietario MapPropietarioRow(SqlDataReader r) => new()
    {
        PropietarioId      = r.GetInt32(r.GetOrdinal("PropietarioId")),
        TiendaId           = r.GetInt32(r.GetOrdinal("TiendaId")),
        TipoPersona        = r.IsDBNull(r.GetOrdinal("TipoPersona"))        ? null : r.GetString(r.GetOrdinal("TipoPersona")),
        RazonSocial        = r.IsDBNull(r.GetOrdinal("RazonSocial"))        ? null : r.GetString(r.GetOrdinal("RazonSocial")),
        Ruc                = r.IsDBNull(r.GetOrdinal("Ruc"))                ? null : r.GetString(r.GetOrdinal("Ruc")),
        Dni                = r.IsDBNull(r.GetOrdinal("Dni"))                ? null : r.GetString(r.GetOrdinal("Dni")),
        RepresentanteLegal = r.IsDBNull(r.GetOrdinal("RepresentanteLegal")) ? null : r.GetString(r.GetOrdinal("RepresentanteLegal")),
        Telefono           = r.IsDBNull(r.GetOrdinal("Telefono"))           ? null : r.GetString(r.GetOrdinal("Telefono")),
        Celular            = r.IsDBNull(r.GetOrdinal("Celular"))            ? null : r.GetString(r.GetOrdinal("Celular")),
        Direccion          = r.IsDBNull(r.GetOrdinal("Direccion"))          ? null : r.GetString(r.GetOrdinal("Direccion")),
        Orden              = r.GetInt32(r.GetOrdinal("Orden")),
        FechaCreacion      = r.GetDateTime(r.GetOrdinal("FechaCreacion")),
    };

    private static void AddPropietarioParameters(SqlCommand command, LocalComercialPropietario p)
    {
        command.Parameters.AddWithValue("@TiendaId",           p.TiendaId);
        command.Parameters.AddWithValue("@TipoPersona",        (object?)p.TipoPersona        ?? DBNull.Value);
        command.Parameters.AddWithValue("@RazonSocial",        (object?)p.RazonSocial        ?? DBNull.Value);
        command.Parameters.AddWithValue("@Ruc",                (object?)p.Ruc                ?? DBNull.Value);
        command.Parameters.AddWithValue("@Dni",                (object?)p.Dni                ?? DBNull.Value);
        command.Parameters.AddWithValue("@RepresentanteLegal", (object?)p.RepresentanteLegal ?? DBNull.Value);
        command.Parameters.AddWithValue("@Telefono",           (object?)p.Telefono           ?? DBNull.Value);
        command.Parameters.AddWithValue("@Celular",            (object?)p.Celular            ?? DBNull.Value);
        command.Parameters.AddWithValue("@Direccion",          (object?)p.Direccion          ?? DBNull.Value);
        command.Parameters.AddWithValue("@Orden",              p.Orden);
        command.Parameters.AddWithValue("@FechaCreacion",      p.FechaCreacion);
    }
}
