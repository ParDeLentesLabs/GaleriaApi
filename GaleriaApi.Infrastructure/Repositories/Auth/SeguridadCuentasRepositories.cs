using System.Data;
using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Domain.Services;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories.Auth;

/// <summary>
/// Intentos fallidos y bloqueo de las cuentas. Las columnas son de dbo.Usuario pero los procedimientos de usuarios no las
/// devuelven, así que se leen y se escriben con SQL propio. Dbo.Usuario tiene un trigger de protección: por eso ninguna
/// de estas sentencias usa OUTPUT sin INTO.
/// </summary>
public sealed class BloqueoIngresoRepository : BaseRepository, IBloqueoIngresoRepository
{
    public BloqueoIngresoRepository(IConfiguration configuration) : base(configuration)
    {
    }

    private async Task<SqlConnection> AbrirAsync()
    {
        var conexion = CreateConnection();
        await conexion.OpenAsync();
        await EsquemaFase2.AsegurarAsync(conexion, CancellationToken.None);
        return conexion;
    }

    private static EstadoBloqueo Leer(SqlDataReader r, int desde = 0) => new(
        Intentos: r.GetInt32(desde),
        BloqueadoHasta: r.IsDBNull(desde + 1) ? null : r.GetDateTimeOffset(desde + 1),
        Rondas: r.GetInt32(desde + 2),
        CuentaBloqueada: r.GetBoolean(desde + 3),
        UltimoFallo: r.IsDBNull(desde + 4) ? null : r.GetDateTimeOffset(desde + 4));

    public async Task<BloqueoGuardado?> ObtenerAsync(int usuarioId)
    {
        await using var conexion = await AbrirAsync();
        await using var comando = new SqlCommand(
            """
            SELECT ISNULL(IntentosFallidos, 0), BloqueadoHasta, ISNULL(BloqueosSeguidos, 0),
                   ISNULL(CuentaBloqueada, 0), UltimoFalloIngreso, RowVersion
            FROM dbo.Usuario
            WHERE UsuarioId = @UsuarioId;
            """, conexion);
        comando.Parameters.AddWithValue("@UsuarioId", usuarioId);

        await using var lector = await comando.ExecuteReaderAsync();
        if (!await lector.ReadAsync()) return null;
        return new BloqueoGuardado(Leer(lector), (byte[])lector[5]);
    }

    public async Task<bool> GuardarAsync(int usuarioId, EstadoBloqueo nuevo, byte[] version)
    {
        await using var conexion = await AbrirAsync();
        await using var comando = new SqlCommand(
            """
            UPDATE dbo.Usuario
            SET IntentosFallidos   = @Intentos,
                BloqueadoHasta     = @Hasta,
                BloqueosSeguidos   = @Rondas,
                CuentaBloqueada    = @Bloqueada,
                CuentaBloqueadaEn  = CASE WHEN @Bloqueada = 1 AND ISNULL(CuentaBloqueada, 0) = 0 THEN SYSUTCDATETIME()
                                          WHEN @Bloqueada = 0 THEN NULL
                                          ELSE CuentaBloqueadaEn END,
                UltimoFalloIngreso = @UltimoFallo
            WHERE UsuarioId = @UsuarioId AND RowVersion = @Version;
            """, conexion);
        comando.Parameters.AddWithValue("@UsuarioId", usuarioId);
        comando.Parameters.AddWithValue("@Intentos", nuevo.Intentos);
        comando.Parameters.Add("@Hasta", SqlDbType.DateTimeOffset).Value = (object?)nuevo.BloqueadoHasta ?? DBNull.Value;
        comando.Parameters.AddWithValue("@Rondas", nuevo.Rondas);
        comando.Parameters.AddWithValue("@Bloqueada", nuevo.CuentaBloqueada);
        comando.Parameters.Add("@UltimoFallo", SqlDbType.DateTimeOffset).Value = (object?)nuevo.UltimoFallo ?? DBNull.Value;
        comando.Parameters.Add("@Version", SqlDbType.Binary, 8).Value = version;

        return await comando.ExecuteNonQueryAsync() == 1;
    }

    public async Task<bool> ReiniciarAsync(int usuarioId)
    {
        await using var conexion = await AbrirAsync();
        await using var comando = new SqlCommand(
            """
            UPDATE dbo.Usuario
            SET IntentosFallidos   = 0,
                BloqueadoHasta     = NULL,
                BloqueosSeguidos   = 0,
                CuentaBloqueada    = 0,
                CuentaBloqueadaEn  = NULL,
                UltimoFalloIngreso = NULL
            WHERE UsuarioId = @UsuarioId
              AND (ISNULL(IntentosFallidos, 0) <> 0 OR BloqueadoHasta IS NOT NULL OR ISNULL(BloqueosSeguidos, 0) <> 0
                   OR ISNULL(CuentaBloqueada, 0) <> 0);
            """, conexion);
        comando.Parameters.AddWithValue("@UsuarioId", usuarioId);
        return await comando.ExecuteNonQueryAsync() > 0;
    }

    public async Task<Dictionary<int, InfoSeguridadUsuario>> ListarAsync()
    {
        var resultado = new Dictionary<int, InfoSeguridadUsuario>();
        await using var conexion = await AbrirAsync();
        await using var comando = new SqlCommand(
            """
            SELECT UsuarioId, ISNULL(IntentosFallidos, 0), BloqueadoHasta, ISNULL(BloqueosSeguidos, 0),
                   ISNULL(CuentaBloqueada, 0), UltimoFalloIngreso, FechaUltimoLogin
            FROM dbo.Usuario;
            """, conexion);
        await using var lector = await comando.ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            resultado[lector.GetInt32(0)] = new InfoSeguridadUsuario(
                Leer(lector, 1),
                lector.IsDBNull(6) ? null : DateTime.SpecifyKind(lector.GetDateTime(6), DateTimeKind.Utc));
        }

        return resultado;
    }

    public async Task RegistrarIngresoAsync(int usuarioId)
    {
        await using var conexion = await AbrirAsync();
        await using var comando = new SqlCommand(
            "UPDATE dbo.Usuario SET FechaUltimoLogin = SYSUTCDATETIME() WHERE UsuarioId = @UsuarioId;", conexion);
        comando.Parameters.AddWithValue("@UsuarioId", usuarioId);
        await comando.ExecuteNonQueryAsync();
    }
}

/// <summary>Sesiones de trabajo abiertas con un token de acceso (dbo.SesionUsuario). Todas las horas son UTC.</summary>
public sealed class SesionUsuarioRepository : BaseRepository, ISesionUsuarioRepository
{
    private static readonly TimeSpan CuantoSeGuardaLoCerrado = TimeSpan.FromDays(30);

    public SesionUsuarioRepository(IConfiguration configuration) : base(configuration)
    {
    }

    private async Task<SqlConnection> AbrirAsync()
    {
        var conexion = CreateConnection();
        await conexion.OpenAsync();
        await EsquemaFase2.AsegurarAsync(conexion, CancellationToken.None);
        return conexion;
    }

    private static DateTime Utc(DateTime valor) => DateTime.SpecifyKind(valor, DateTimeKind.Utc);

    private static SesionUsuario Leer(SqlDataReader r, int desde = 0) => new()
    {
        SesionId = r.GetGuid(desde),
        UsuarioId = r.GetInt32(desde + 1),
        EmpresaId = r.IsDBNull(desde + 2) ? null : r.GetInt32(desde + 2),
        InicioUtc = Utc(r.GetDateTime(desde + 3)),
        UltimaActividadUtc = Utc(r.GetDateTime(desde + 4)),
        ExpiraEnUtc = Utc(r.GetDateTime(desde + 5)),
        CerradaEnUtc = r.IsDBNull(desde + 6) ? null : Utc(r.GetDateTime(desde + 6)),
        MotivoCierre = r.IsDBNull(desde + 7) ? null : r.GetString(desde + 7),
        Ip = r.IsDBNull(desde + 8) ? null : r.GetString(desde + 8),
        Navegador = r.IsDBNull(desde + 9) ? null : r.GetString(desde + 9),
    };

    private const string Columnas =
        "s.SesionId, s.UsuarioId, s.EmpresaId, s.InicioUtc, s.UltimaActividadUtc, s.ExpiraEnUtc, s.CerradaEnUtc, s.MotivoCierre, s.Ip, s.Navegador";

    public async Task CrearAsync(SesionUsuario sesion)
    {
        await using var conexion = await AbrirAsync();
        await using var comando = new SqlCommand(
            """
            INSERT INTO dbo.SesionUsuario (SesionId, UsuarioId, EmpresaId, InicioUtc, UltimaActividadUtc, ExpiraEnUtc, Ip, Navegador)
            VALUES (@SesionId, @UsuarioId, @EmpresaId, @Inicio, @Actividad, @Expira, @Ip, @Navegador);

            -- Lo viejo se borra de paso: no hace falta un proceso aparte.
            DELETE FROM dbo.SesionUsuario
            WHERE ExpiraEnUtc < @Corte OR CerradaEnUtc < @Corte;
            """, conexion);
        comando.Parameters.AddWithValue("@SesionId", sesion.SesionId);
        comando.Parameters.AddWithValue("@UsuarioId", sesion.UsuarioId);
        comando.Parameters.AddWithValue("@EmpresaId", (object?)sesion.EmpresaId ?? DBNull.Value);
        comando.Parameters.AddWithValue("@Inicio", sesion.InicioUtc);
        comando.Parameters.AddWithValue("@Actividad", sesion.UltimaActividadUtc);
        comando.Parameters.AddWithValue("@Expira", sesion.ExpiraEnUtc);
        comando.Parameters.AddWithValue("@Ip", (object?)sesion.Ip ?? DBNull.Value);
        comando.Parameters.AddWithValue("@Navegador", (object?)sesion.Navegador ?? DBNull.Value);
        comando.Parameters.AddWithValue("@Corte", sesion.InicioUtc - CuantoSeGuardaLoCerrado);
        await comando.ExecuteNonQueryAsync();
    }

    public async Task<SesionUsuario?> ObtenerAsync(Guid sesionId)
    {
        await using var conexion = await AbrirAsync();
        await using var comando = new SqlCommand($"SELECT {Columnas} FROM dbo.SesionUsuario s WHERE s.SesionId = @SesionId;", conexion);
        comando.Parameters.AddWithValue("@SesionId", sesionId);
        await using var lector = await comando.ExecuteReaderAsync();
        return await lector.ReadAsync() ? Leer(lector) : null;
    }

    public async Task TocarAsync(Guid sesionId, DateTime ahoraUtc)
    {
        await using var conexion = await AbrirAsync();
        await using var comando = new SqlCommand(
            "UPDATE dbo.SesionUsuario SET UltimaActividadUtc = @Ahora WHERE SesionId = @SesionId AND CerradaEnUtc IS NULL;", conexion);
        comando.Parameters.AddWithValue("@SesionId", sesionId);
        comando.Parameters.AddWithValue("@Ahora", ahoraUtc);
        await comando.ExecuteNonQueryAsync();
    }

    public async Task CambiarGaleriaAsync(Guid sesionId, int empresaId)
    {
        await using var conexion = await AbrirAsync();
        await using var comando = new SqlCommand(
            "UPDATE dbo.SesionUsuario SET EmpresaId = @EmpresaId WHERE SesionId = @SesionId AND CerradaEnUtc IS NULL;", conexion);
        comando.Parameters.AddWithValue("@SesionId", sesionId);
        comando.Parameters.AddWithValue("@EmpresaId", empresaId);
        await comando.ExecuteNonQueryAsync();
    }

    public async Task<bool> CerrarAsync(Guid sesionId, string motivo, DateTime ahoraUtc)
    {
        await using var conexion = await AbrirAsync();
        await using var comando = new SqlCommand(
            "UPDATE dbo.SesionUsuario SET CerradaEnUtc = @Ahora, MotivoCierre = @Motivo WHERE SesionId = @SesionId AND CerradaEnUtc IS NULL;",
            conexion);
        comando.Parameters.AddWithValue("@SesionId", sesionId);
        comando.Parameters.AddWithValue("@Ahora", ahoraUtc);
        comando.Parameters.AddWithValue("@Motivo", motivo);
        return await comando.ExecuteNonQueryAsync() > 0;
    }

    public async Task<int> CerrarDeUsuariosAsync(IReadOnlyCollection<int> usuarioIds, string motivo, DateTime ahoraUtc, Guid? excepto)
    {
        if (usuarioIds.Count == 0) return 0;

        await using var conexion = await AbrirAsync();
        var parametros = usuarioIds.Select((_, i) => $"@U{i}").ToArray();
        await using var comando = new SqlCommand(
            $"""
            UPDATE dbo.SesionUsuario
            SET CerradaEnUtc = @Ahora, MotivoCierre = @Motivo
            WHERE CerradaEnUtc IS NULL
              AND UsuarioId IN ({string.Join(',', parametros)})
              AND (@Excepto IS NULL OR SesionId <> @Excepto);
            """, conexion);
        comando.Parameters.AddWithValue("@Ahora", ahoraUtc);
        comando.Parameters.AddWithValue("@Motivo", motivo);
        comando.Parameters.Add("@Excepto", SqlDbType.UniqueIdentifier).Value = (object?)excepto ?? DBNull.Value;
        var i = 0;
        foreach (var id in usuarioIds) comando.Parameters.AddWithValue(parametros[i++], id);
        return await comando.ExecuteNonQueryAsync();
    }

    public async Task<List<SesionActiva>> ListarActivasAsync(DateTime ahoraUtc, TimeSpan inactividad)
    {
        var lista = new List<SesionActiva>();
        await using var conexion = await AbrirAsync();
        await using var comando = new SqlCommand(
            $"""
            SELECT {Columnas}, u.Email, u.Nombre, ISNULL(NULLIF(e.NombreComercial, ''), e.RazonSocial)
            FROM dbo.SesionUsuario s
            JOIN dbo.Usuario u ON u.UsuarioId = s.UsuarioId
            LEFT JOIN dbo.Empresa e ON e.EmpresaId = s.EmpresaId
            WHERE s.CerradaEnUtc IS NULL
              AND s.ExpiraEnUtc > @Ahora
              AND s.UltimaActividadUtc > @Limite
            ORDER BY s.UltimaActividadUtc DESC;
            """, conexion);
        comando.Parameters.AddWithValue("@Ahora", ahoraUtc);
        comando.Parameters.AddWithValue("@Limite", ahoraUtc - inactividad);
        await using var lector = await comando.ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            lista.Add(new SesionActiva
            {
                Sesion = Leer(lector),
                Email = lector.GetString(10),
                Nombre = lector.GetString(11),
                Galeria = lector.IsDBNull(12) ? null : lector.GetString(12),
            });
        }

        return lista;
    }
}

/// <summary>Avisos para los SuperAdmin (dbo.AvisoSeguridad).</summary>
public sealed class AvisoSeguridadRepository : BaseRepository, IAvisoSeguridadRepository
{
    public AvisoSeguridadRepository(IConfiguration configuration) : base(configuration)
    {
    }

    private async Task<SqlConnection> AbrirAsync()
    {
        var conexion = CreateConnection();
        await conexion.OpenAsync();
        await EsquemaFase2.AsegurarAsync(conexion, CancellationToken.None);
        return conexion;
    }

    public async Task CrearAsync(string tipo, int? usuarioId, string titulo, string? detalle)
    {
        await using var conexion = await AbrirAsync();
        await using var comando = new SqlCommand(
            """
            INSERT INTO dbo.AvisoSeguridad (Tipo, UsuarioId, Titulo, Detalle)
            VALUES (@Tipo, @UsuarioId, @Titulo, @Detalle);
            """, conexion);
        comando.Parameters.AddWithValue("@Tipo", tipo);
        comando.Parameters.AddWithValue("@UsuarioId", (object?)usuarioId ?? DBNull.Value);
        comando.Parameters.AddWithValue("@Titulo", Recortar(titulo, 200)!);
        comando.Parameters.AddWithValue("@Detalle", (object?)Recortar(detalle, 1000) ?? DBNull.Value);
        await comando.ExecuteNonQueryAsync();
    }

    public async Task<List<AvisoSeguridad>> ListarPendientesAsync(int tomar)
    {
        var lista = new List<AvisoSeguridad>();
        await using var conexion = await AbrirAsync();
        await using var comando = new SqlCommand(
            """
            SELECT TOP (@Tomar) AvisoSeguridadId, Tipo, UsuarioId, Titulo, Detalle, FechaUtc
            FROM dbo.AvisoSeguridad
            WHERE Atendido = 0
            ORDER BY AvisoSeguridadId DESC;
            """, conexion);
        comando.Parameters.AddWithValue("@Tomar", Math.Clamp(tomar, 1, 200));
        await using var lector = await comando.ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            lista.Add(new AvisoSeguridad
            {
                AvisoSeguridadId = lector.GetInt32(0),
                Tipo = lector.GetString(1),
                UsuarioId = lector.IsDBNull(2) ? null : lector.GetInt32(2),
                Titulo = lector.GetString(3),
                Detalle = lector.IsDBNull(4) ? null : lector.GetString(4),
                FechaUtc = DateTime.SpecifyKind(lector.GetDateTime(5), DateTimeKind.Utc),
            });
        }

        return lista;
    }

    public async Task<bool> AtenderAsync(int avisoId, int? atendidoPor)
    {
        await using var conexion = await AbrirAsync();
        await using var comando = new SqlCommand(
            """
            UPDATE dbo.AvisoSeguridad
            SET Atendido = 1, AtendidoPor = @Por, AtendidoUtc = SYSUTCDATETIME()
            WHERE AvisoSeguridadId = @Id AND Atendido = 0;
            """, conexion);
        comando.Parameters.AddWithValue("@Id", avisoId);
        comando.Parameters.AddWithValue("@Por", (object?)atendidoPor ?? DBNull.Value);
        return await comando.ExecuteNonQueryAsync() > 0;
    }

    public async Task<int> AtenderDeUsuarioAsync(int usuarioId, string tipo, int? atendidoPor)
    {
        await using var conexion = await AbrirAsync();
        await using var comando = new SqlCommand(
            """
            UPDATE dbo.AvisoSeguridad
            SET Atendido = 1, AtendidoPor = @Por, AtendidoUtc = SYSUTCDATETIME()
            WHERE UsuarioId = @UsuarioId AND Tipo = @Tipo AND Atendido = 0;
            """, conexion);
        comando.Parameters.AddWithValue("@UsuarioId", usuarioId);
        comando.Parameters.AddWithValue("@Tipo", tipo);
        comando.Parameters.AddWithValue("@Por", (object?)atendidoPor ?? DBNull.Value);
        return await comando.ExecuteNonQueryAsync();
    }

    private static string? Recortar(string? texto, int largo)
    {
        if (texto is null) return null;
        return texto.Length <= largo ? texto : texto[..largo];
    }
}

/// <summary>Consultas de Accesos para el tope de SuperAdmin y el alcance de cada administrador.</summary>
public sealed class ControlAccesosRepository : BaseRepository, IControlAccesosRepository
{
    public ControlAccesosRepository(IConfiguration configuration) : base(configuration)
    {
    }

    private const string EsSuperAdminSql =
        """
        (u.IsSuperAdmin = 1 OR EXISTS (
            SELECT 1 FROM dbo.UsuarioRoles ur
            JOIN dbo.Roles r ON r.RoleId = ur.RolId
            WHERE ur.UsuarioId = u.UsuarioId AND r.Name = N'SuperAdmin'))
        """;

    public async Task<int> ContarSuperAdminsAsync(bool soloActivas)
    {
        await using var conexion = CreateConnection();
        await conexion.OpenAsync();
        await using var comando = new SqlCommand(
            $"""
            SELECT COUNT(*) FROM dbo.Usuario u
            WHERE {EsSuperAdminSql}
              AND {(soloActivas ? "u.Estado = N'Activo'" : "ISNULL(u.Estado, N'') <> N'Eliminado'")};
            """, conexion);
        return Convert.ToInt32(await comando.ExecuteScalarAsync());
    }

    public async Task<HashSet<int>> ListarIdsSuperAdminAsync()
    {
        var ids = new HashSet<int>();
        await using var conexion = CreateConnection();
        await conexion.OpenAsync();
        await using var comando = new SqlCommand($"SELECT u.UsuarioId FROM dbo.Usuario u WHERE {EsSuperAdminSql};", conexion);
        await using var lector = await comando.ExecuteReaderAsync();
        while (await lector.ReadAsync()) ids.Add(lector.GetInt32(0));
        return ids;
    }

    public async Task<List<int>> ListarUsuarioIdsPorRolAsync(int rolId)
    {
        var ids = new List<int>();
        await using var conexion = CreateConnection();
        await conexion.OpenAsync();
        await using var comando = new SqlCommand("SELECT DISTINCT UsuarioId FROM dbo.UsuarioRoles WHERE RolId = @RolId;", conexion);
        comando.Parameters.AddWithValue("@RolId", rolId);
        await using var lector = await comando.ExecuteReaderAsync();
        while (await lector.ReadAsync()) ids.Add(lector.GetInt32(0));
        return ids;
    }

    public async Task<HashSet<int>> ListarUsuarioIdsDeGaleriasAsync(IReadOnlyCollection<int> empresaIds)
    {
        var ids = new HashSet<int>();
        if (empresaIds.Count == 0) return ids;

        await using var conexion = CreateConnection();
        await conexion.OpenAsync();
        var parametros = empresaIds.Select((_, i) => $"@E{i}").ToArray();
        await using var comando = new SqlCommand(
            $"SELECT DISTINCT UsuarioId FROM dbo.UsuarioEmpresa WHERE ISNULL(Activo, 1) = 1 AND EmpresaId IN ({string.Join(',', parametros)});",
            conexion);
        var n = 0;
        foreach (var id in empresaIds) comando.Parameters.AddWithValue(parametros[n++], id);
        await using var lector = await comando.ExecuteReaderAsync();
        while (await lector.ReadAsync()) ids.Add(lector.GetInt32(0));
        return ids;
    }
}
