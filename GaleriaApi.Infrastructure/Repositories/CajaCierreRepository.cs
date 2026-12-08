using System.Data;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>Cierres de caja (dbo.CajaCierre) y reaperturas (dbo.CajaReapertura), migración 045.</summary>
public sealed class CajaCierreRepository : BaseRepository, ICajaCierreRepository
{
    public CajaCierreRepository(IConfiguration configuration) : base(configuration) { }

    private async Task<SqlConnection> AbrirAsync(CancellationToken ct)
    {
        var conn = CreateConnection();
        await conn.OpenAsync(ct);
        await EsquemaFase2.AsegurarAsync(conn, ct);
        return conn;
    }

    private const string ColumnasCierre = """
        EmpresaId, Fecha, Automatico, UsuarioId, Usuario, IngresoSoles, SalidaSoles, IngresoDolares, SalidaDolares, Recibos, FechaRegistro
        """;

    private static CajaCierre LeerCierre(SqlDataReader r) => new()
    {
        EmpresaId      = r.GetInt32(0),
        Fecha          = r.GetDateTime(1),
        Automatico     = r.GetBoolean(2),
        UsuarioId      = r.IsDBNull(3) ? null : r.GetInt32(3),
        Usuario        = r.IsDBNull(4) ? null : r.GetString(4),
        IngresoSoles   = r.GetDecimal(5),
        SalidaSoles    = r.GetDecimal(6),
        IngresoDolares = r.GetDecimal(7),
        SalidaDolares  = r.GetDecimal(8),
        Recibos        = r.GetInt32(9),
        FechaRegistro  = r.GetDateTime(10),
    };

    public async Task<CajaCierre?> ObtenerAsync(int empresaId, DateTime fecha, CancellationToken ct = default)
    {
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand(
            $"SELECT {ColumnasCierre} FROM dbo.CajaCierre WHERE EmpresaId = @EmpresaId AND Fecha = @Fecha;", conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.Add("@Fecha", SqlDbType.Date).Value = fecha.Date;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? LeerCierre(r) : null;
    }

    public async Task<IReadOnlyList<CajaCierre>> ListarAsync(int empresaId, DateTime desde, DateTime hasta, CancellationToken ct = default)
    {
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand($"""
            SELECT {ColumnasCierre} FROM dbo.CajaCierre
            WHERE EmpresaId = @EmpresaId AND Fecha BETWEEN @Desde AND @Hasta
            ORDER BY Fecha DESC;
            """, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.Add("@Desde", SqlDbType.Date).Value = desde.Date;
        cmd.Parameters.Add("@Hasta", SqlDbType.Date).Value = hasta.Date;
        var lista = new List<CajaCierre>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lista.Add(LeerCierre(r));
        return lista;
    }

    public async Task<bool> GuardarAsync(CajaCierre c, CancellationToken ct = default)
    {
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand("""
            IF NOT EXISTS (SELECT 1 FROM dbo.CajaCierre WITH (UPDLOCK, HOLDLOCK) WHERE EmpresaId = @EmpresaId AND Fecha = @Fecha)
            BEGIN
                INSERT INTO dbo.CajaCierre (EmpresaId, Fecha, Automatico, UsuarioId, Usuario, IngresoSoles, SalidaSoles,
                                            IngresoDolares, SalidaDolares, Recibos)
                VALUES (@EmpresaId, @Fecha, @Automatico, @UsuarioId, @Usuario, @IngresoSoles, @SalidaSoles,
                        @IngresoDolares, @SalidaDolares, @Recibos);
                SELECT 1;
            END
            ELSE SELECT 0;
            """, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", c.EmpresaId);
        cmd.Parameters.Add("@Fecha", SqlDbType.Date).Value = c.Fecha.Date;
        cmd.Parameters.AddWithValue("@Automatico", c.Automatico);
        cmd.Parameters.AddWithValue("@UsuarioId", (object?)c.UsuarioId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Usuario", (object?)c.Usuario ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@IngresoSoles", c.IngresoSoles);
        cmd.Parameters.AddWithValue("@SalidaSoles", c.SalidaSoles);
        cmd.Parameters.AddWithValue("@IngresoDolares", c.IngresoDolares);
        cmd.Parameters.AddWithValue("@SalidaDolares", c.SalidaDolares);
        cmd.Parameters.AddWithValue("@Recibos", c.Recibos);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1;
    }

    public async Task RegistrarReaperturaAsync(CajaReapertura a, CancellationToken ct = default)
    {
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand("""
            INSERT INTO dbo.CajaReapertura (EmpresaId, Fecha, Accion, Recibo, Motivo, UsuarioId, Usuario)
            VALUES (@EmpresaId, @Fecha, @Accion, @Recibo, @Motivo, @UsuarioId, @Usuario);
            """, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", a.EmpresaId);
        cmd.Parameters.Add("@Fecha", SqlDbType.Date).Value = a.Fecha.Date;
        cmd.Parameters.AddWithValue("@Accion", a.Accion);
        cmd.Parameters.AddWithValue("@Recibo", (object?)a.Recibo ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Motivo", a.Motivo);
        cmd.Parameters.AddWithValue("@UsuarioId", (object?)a.UsuarioId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Usuario", (object?)a.Usuario ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<CajaReapertura>> ListarReaperturasAsync(int empresaId, DateTime desde, DateTime hasta, CancellationToken ct = default)
    {
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand("""
            SELECT CajaReaperturaId, EmpresaId, Fecha, Accion, Recibo, Motivo, UsuarioId, Usuario, FechaRegistro
            FROM dbo.CajaReapertura
            WHERE EmpresaId = @EmpresaId AND Fecha BETWEEN @Desde AND @Hasta
            ORDER BY FechaRegistro DESC, CajaReaperturaId DESC;
            """, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.Add("@Desde", SqlDbType.Date).Value = desde.Date;
        cmd.Parameters.Add("@Hasta", SqlDbType.Date).Value = hasta.Date;
        var lista = new List<CajaReapertura>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            lista.Add(new CajaReapertura
            {
                CajaReaperturaId = r.GetInt32(0),
                EmpresaId        = r.GetInt32(1),
                Fecha            = r.GetDateTime(2),
                Accion           = r.GetString(3),
                Recibo           = r.IsDBNull(4) ? null : r.GetString(4),
                Motivo           = r.GetString(5),
                UsuarioId        = r.IsDBNull(6) ? null : r.GetInt32(6),
                Usuario          = r.IsDBNull(7) ? null : r.GetString(7),
                FechaRegistro    = r.GetDateTime(8),
            });
        }
        return lista;
    }

    public async Task<DateTime?> FechaDeReciboAsync(int empresaId, string recibo, CancellationToken ct = default)
    {
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand("""
            SELECT TOP 1 Fecha FROM dbo.Movimiento
            WHERE EmpresaId = @EmpresaId AND LTRIM(RTRIM(Recibo)) = @Recibo AND Serie IS NOT NULL
            ORDER BY MovimientoId DESC;
            """, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Recibo", recibo.Trim());
        var v = await cmd.ExecuteScalarAsync(ct);
        return v is DateTime d ? d : null;
    }

    public async Task<IReadOnlyList<DateTime>> DiasSinCerrarAsync(int empresaId, DateTime desde, DateTime antesDe, CancellationToken ct = default)
    {
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand("""
            SELECT DISTINCT CAST(m.Fecha AS date) AS Dia
            FROM dbo.Movimiento m
            WHERE m.EmpresaId = @EmpresaId AND m.Serie IS NOT NULL
              AND m.Fecha >= @Desde AND m.Fecha < @AntesDe
              AND NOT EXISTS (SELECT 1 FROM dbo.CajaCierre c WHERE c.EmpresaId = m.EmpresaId AND c.Fecha = CAST(m.Fecha AS date))
            ORDER BY Dia;
            """, conn);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.Add("@Desde", SqlDbType.Date).Value = desde.Date;
        cmd.Parameters.Add("@AntesDe", SqlDbType.Date).Value = antesDe.Date;
        var dias = new List<DateTime>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) dias.Add(r.GetDateTime(0));
        return dias;
    }

    public async Task<IReadOnlyList<int>> GaleriasActivasAsync(CancellationToken ct = default)
    {
        await using var conn = await AbrirAsync(ct);
        await using var cmd = new SqlCommand("SELECT EmpresaId FROM dbo.Empresa WHERE Activo = 1;", conn);
        var ids = new List<int>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }
}
