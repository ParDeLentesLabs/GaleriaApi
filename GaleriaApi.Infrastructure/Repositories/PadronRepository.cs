using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Text;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class PadronRepository : BaseRepository, IPadronRepository
{
    private readonly ILogger<PadronRepository> _logger;

    public PadronRepository(IConfiguration configuration, ILogger<PadronRepository> logger) : base(configuration)
    {
        _logger = logger;
    }

    public async Task<IReadOnlyList<Padron>> ListarPorEmpresaAsync(int empresaId, CancellationToken cancellationToken = default)
    {
        // Las marcas «Alquileres» y «Mantenimiento» salen de las cuotas (SqlBanderas), no de lo guardado. Es la lista
        // completa: el resumen recorre Movimiento una sola vez en vez de mirar las cuotas de cada contrato.
        var sql = $"""
            SELECT
                p.PadronId,
                (SELECT CONVERT(bigint, pv.RowVersion) FROM dbo.Padron pv WHERE pv.PadronId = p.PadronId) AS Version, -- S-32: la vista PadronActivo no la trae
                p.EmpresaId,
                p.Puesto,
                p.Reg,
                p.PisoId,
                CASE WHEN p.PisoId IS NOT NULL THEN COALESCE(NULLIF(piso.Nombre, ''), CAST(piso.Numero AS NVARCHAR(50))) ELSE NULLIF(p.PisoTexto, '') END AS PisoNombre,
                p.PisoTexto,
                ISNULL(i.Nombre, p.Nombre) AS Nombre,
                p.Situacion,
                ISNULL(i.Ruc, p.Ruc) AS Ruc,
                ISNULL(i.Dni, p.Dni) AS Dni,
                ISNULL(i.RepresentanteLegal, p.RepresentanteLegal) AS RepresentanteLegal,
                ISNULL(i.Telefono, p.Telefono) AS Telefono,
                ISNULL(i.Celular, p.Celular) AS Celular,
                ISNULL(i.Fax, p.Fax) AS Fax,
                ISNULL(i.Direccion, p.Direccion) AS Direccion,
                p.NumeroPartida,
                p.NumeroCarnet,
                p.Observaciones,
                p.Metraje,
                p.PagoMensual,
                p.FechaInicio,
                p.FechaFin,
                p.NumeroMeses,
                p.Orden,
                p.Moneda,
                p.Libre,
                {SqlBanderas.AlquilerDe("p", "bf")} AS CancelaAlquiler,
                {SqlBanderas.MantenimientoDe("p", "bf")} AS CancelaMantenimiento,
                p.Upe,
                p.InquilinoId,
                p.TiendaId,
                p.Activo AS ActivoRaw
            FROM dbo.PadronActivo p WITH (NOLOCK)
            LEFT JOIN dbo.Piso piso WITH (NOLOCK) ON piso.PisoId = p.PisoId
            LEFT JOIN dbo.Inquilino i WITH (NOLOCK) ON i.InquilinoId = p.InquilinoId
            {SqlBanderas.Resumen("p", "bf", sinBloqueo: true)}
            WHERE p.EmpresaId = @EmpresaId
            ORDER BY p.Puesto, p.Reg;
            """;

        var items = new List<Padron>();

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(Map(reader));
        }

        return items;
    }

    public async Task<(IReadOnlyList<Padron> Items, int TotalCount, IReadOnlyList<string> Pisos, IDictionary<string, int> ConteosSituacion)> ListarPaginadoPorEmpresaAsync(
        int empresaId,
        string? busqueda,
        string? piso,
        bool incluirInactivas,
        string? situacion,
        string? orderMode,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var normalizedOrderMode = string.IsNullOrWhiteSpace(orderMode)
            ? "TIENDA"
            : orderMode.Trim().ToUpperInvariant();

        // Base WHERE — applied to conteos query (without situacion filter so KPIs reflect full scope)
        var whereBase = new StringBuilder("WHERE p.EmpresaId = @EmpresaId");
        if (!string.IsNullOrWhiteSpace(busqueda))
        {
            whereBase.Append(" AND (UPPER(ISNULL(p.Puesto, '')) LIKE @Busqueda OR ISNULL(CONVERT(varchar(20), p.Reg), '') LIKE @Busqueda OR UPPER(ISNULL(i.Nombre, ISNULL(p.Nombre, ''))) LIKE @Busqueda OR UPPER(ISNULL(i.Ruc, ISNULL(p.Ruc, ''))) LIKE @Busqueda OR UPPER(ISNULL(i.Dni, ISNULL(p.Dni, ''))) LIKE @Busqueda OR UPPER(ISNULL(p.Situacion, '')) LIKE @Busqueda)");
        }

        if (!string.IsNullOrWhiteSpace(piso))
        {
            whereBase.Append(" AND UPPER(LTRIM(RTRIM(ISNULL(CASE WHEN p.PisoId IS NOT NULL THEN COALESCE(NULLIF(piso.Nombre, ''), CAST(piso.Numero AS NVARCHAR(50))) ELSE NULLIF(p.PisoTexto, '') END, '')))) = @Piso");
        }

        if (!incluirInactivas)
        {
            whereBase.Append(" AND UPPER(LTRIM(RTRIM(ISNULL(p.Activo, '')))) NOT IN ('N', '0', 'FALSE')");
        }

        // Full WHERE — adds situacion filter for data/count queries
        var where = new StringBuilder(whereBase.ToString());
        // «SIN» son las fichas sin situación: las hay en los datos de FoxPro y antes no se
        // podían listar porque un filtro vacío se ignoraba.
        var normalizedSituacion = situacion?.Trim().ToUpperInvariant();
        var filtrarSituacion = !string.IsNullOrEmpty(normalizedSituacion);
        if (normalizedSituacion == "SIN") normalizedSituacion = "";
        if (filtrarSituacion)
        {
            where.Append(" AND UPPER(ISNULL(p.Situacion, '')) = @Situacion");
        }

        var orderBy = normalizedOrderMode switch
        {
            "INQUILINO" => "ORDER BY ISNULL(i.Nombre, ISNULL(p.Nombre, '')), ISNULL(p.Puesto, ''), ISNULL(p.Reg, 0)",
            // Por piso: primero el orden físico del edificio (sótanos, luego 1, 2, 3…).
            "PISO_TIENDA" => "ORDER BY CASE WHEN p.PisoId IS NULL THEN 1 ELSE 0 END, piso.Numero, ISNULL(CASE WHEN p.PisoId IS NOT NULL THEN COALESCE(NULLIF(piso.Nombre, ''), CAST(piso.Numero AS NVARCHAR(50))) ELSE NULLIF(p.PisoTexto, '') END, ''), ISNULL(p.Puesto, ''), ISNULL(p.Reg, 0)",
            _ => "ORDER BY ISNULL(p.Puesto, ''), ISNULL(p.Reg, 0)"
        };

        var sanitizedPage = page < 1 ? 1 : page;
        var sanitizedPageSize = pageSize < 1 ? 25 : Math.Min(pageSize, 200);
        var countSql = $"""
            SELECT COUNT(1)
            FROM dbo.PadronActivo p WITH (NOLOCK)
            LEFT JOIN dbo.Piso piso WITH (NOLOCK) ON piso.PisoId = p.PisoId
            LEFT JOIN dbo.Inquilino i WITH (NOLOCK) ON i.InquilinoId = p.InquilinoId
            {where};
            """;

        var dataSql = $"""
            ;WITH Ranked AS (
                SELECT
                    p.PadronId,
                    (SELECT CONVERT(bigint, pv.RowVersion) FROM dbo.Padron pv WHERE pv.PadronId = p.PadronId) AS Version, -- S-32: la vista PadronActivo no la trae
                    p.EmpresaId,
                    p.Puesto,
                    p.Reg,
                    p.PisoId,
                    CASE WHEN p.PisoId IS NOT NULL THEN COALESCE(NULLIF(piso.Nombre, ''), CAST(piso.Numero AS NVARCHAR(50))) ELSE NULLIF(p.PisoTexto, '') END AS PisoNombre,
                    p.PisoTexto,
                    ISNULL(i.Nombre, p.Nombre) AS Nombre,
                    p.Situacion,
                    ISNULL(i.Ruc, p.Ruc) AS Ruc,
                    ISNULL(i.Dni, p.Dni) AS Dni,
                    ISNULL(i.RepresentanteLegal, p.RepresentanteLegal) AS RepresentanteLegal,
                    ISNULL(i.Telefono, p.Telefono) AS Telefono,
                    ISNULL(i.Celular, p.Celular) AS Celular,
                    ISNULL(i.Fax, p.Fax) AS Fax,
                    ISNULL(i.Direccion, p.Direccion) AS Direccion,
                    p.NumeroPartida,
                    p.NumeroCarnet,
                    p.Observaciones,
                    p.Metraje,
                    p.PagoMensual,
                    p.FechaInicio,
                    p.FechaFin,
                    p.NumeroMeses,
                    p.Orden,
                    p.Moneda,
                    p.Libre,
                    {SqlBanderas.Alquiler("p", sinBloqueo: true)} AS CancelaAlquiler,
                    {SqlBanderas.Mantenimiento("p", sinBloqueo: true)} AS CancelaMantenimiento,
                    p.Upe,
                    p.InquilinoId,
                    p.TiendaId,
                    p.Activo AS ActivoRaw,
                    ROW_NUMBER() OVER ({orderBy}) AS RowNum
                FROM dbo.PadronActivo p WITH (NOLOCK)
                LEFT JOIN dbo.Piso piso WITH (NOLOCK) ON piso.PisoId = p.PisoId
                LEFT JOIN dbo.Inquilino i WITH (NOLOCK) ON i.InquilinoId = p.InquilinoId
                {where}
            )
            SELECT
                PadronId,
                Version,
                EmpresaId,
                Puesto,
                Reg,
                PisoId,
                PisoNombre,
                PisoTexto,
                Nombre,
                Situacion,
                Ruc,
                Dni,
                RepresentanteLegal,
                Telefono,
                Celular,
                Fax,
                Direccion,
                NumeroPartida,
                NumeroCarnet,
                Observaciones,
                Metraje,
                PagoMensual,
                FechaInicio,
                FechaFin,
                NumeroMeses,
                Orden,
                Moneda,
                Libre,
                CancelaAlquiler,
                CancelaMantenimiento,
                Upe,
                InquilinoId,
                TiendaId,
                ActivoRaw
            FROM Ranked
            WHERE RowNum BETWEEN @StartRow AND @EndRow
            ORDER BY RowNum;
            """;

        // Los pisos salen en orden físico (sótanos primero y luego 1, 2, 3…), no alfabético:
        // alfabéticamente «Piso 10» caía antes que «Piso 2» y el sótano al final.
        var pisosSql = """
            SELECT PisoNombre
            FROM (
                SELECT DISTINCT
                       CASE WHEN p.PisoId IS NOT NULL
                            THEN COALESCE(NULLIF(piso.Nombre, ''), CAST(piso.Numero AS NVARCHAR(50)))
                            ELSE NULLIF(p.PisoTexto, '') END AS PisoNombre,
                       CASE WHEN p.PisoId IS NOT NULL THEN piso.Numero END AS Numero
                FROM dbo.PadronActivo p WITH (NOLOCK)
                LEFT JOIN dbo.Piso piso WITH (NOLOCK) ON piso.PisoId = p.PisoId
                WHERE p.EmpresaId = @EmpresaId
            ) q
            ORDER BY CASE WHEN q.Numero IS NULL THEN 1 ELSE 0 END, q.Numero, q.PisoNombre;
            """;

        var conteosSql = $"""
            SELECT UPPER(ISNULL(p.Situacion, '')) AS Situacion, COUNT(1) AS Conteo
            FROM dbo.PadronActivo p WITH (NOLOCK)
            LEFT JOIN dbo.Piso piso WITH (NOLOCK) ON piso.PisoId = p.PisoId
            LEFT JOIN dbo.Inquilino i WITH (NOLOCK) ON i.InquilinoId = p.InquilinoId
            {whereBase}
            GROUP BY UPPER(ISNULL(p.Situacion, ''));
            """;

        var items = new List<Padron>();
        var pisos = new List<string>();
        var conteosSituacion = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var totalCount = 0;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using (var command = new SqlCommand(countSql, connection))
        {
            command.Parameters.AddWithValue("@EmpresaId", empresaId);

            if (!string.IsNullOrWhiteSpace(busqueda))
                command.Parameters.AddWithValue("@Busqueda", $"%{busqueda.Trim().ToUpperInvariant()}%");
            if (!string.IsNullOrWhiteSpace(piso))
                command.Parameters.AddWithValue("@Piso", piso.Trim().ToUpperInvariant());
            if (filtrarSituacion)
                command.Parameters.AddWithValue("@Situacion", normalizedSituacion);

            var countResult = await command.ExecuteScalarAsync(cancellationToken);
            totalCount = countResult is null || countResult == DBNull.Value ? 0 : Convert.ToInt32(countResult);
        }

        await using (var command = new SqlCommand(dataSql, connection))
        {
            command.Parameters.AddWithValue("@EmpresaId", empresaId);
            command.Parameters.AddWithValue("@StartRow", (sanitizedPage - 1) * sanitizedPageSize + 1);
            command.Parameters.AddWithValue("@EndRow", sanitizedPage * sanitizedPageSize);

            if (!string.IsNullOrWhiteSpace(busqueda))
                command.Parameters.AddWithValue("@Busqueda", $"%{busqueda.Trim().ToUpperInvariant()}%");
            if (!string.IsNullOrWhiteSpace(piso))
                command.Parameters.AddWithValue("@Piso", piso.Trim().ToUpperInvariant());
            if (filtrarSituacion)
                command.Parameters.AddWithValue("@Situacion", normalizedSituacion);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                items.Add(Map(reader));
            }
        }

        await using (var command = new SqlCommand(pisosSql, connection))
        {
            command.Parameters.AddWithValue("@EmpresaId", empresaId);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                if (!reader.IsDBNull(reader.GetOrdinal("PisoNombre")))
                    pisos.Add(reader.GetString(reader.GetOrdinal("PisoNombre")));
            }
        }

        await using (var command = new SqlCommand(conteosSql, connection))
        {
            command.Parameters.AddWithValue("@EmpresaId", empresaId);

            if (!string.IsNullOrWhiteSpace(busqueda))
                command.Parameters.AddWithValue("@Busqueda", $"%{busqueda.Trim().ToUpperInvariant()}%");
            if (!string.IsNullOrWhiteSpace(piso))
                command.Parameters.AddWithValue("@Piso", piso.Trim().ToUpperInvariant());

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var sit = reader.IsDBNull(0) ? "" : reader.GetString(0);
                var cnt = reader.GetInt32(1);
                conteosSituacion[sit] = cnt;
            }
        }

        return (items, totalCount, pisos.Distinct(StringComparer.OrdinalIgnoreCase).ToList(), conteosSituacion);
    }

    public async Task<Padron?> ObtenerPendienteAsync(int empresaId, string puesto, string dni, CancellationToken cancellationToken = default)
    {
        // «Pendiente» es el alquiler que tiene cuotas con saldo (SqlBanderas), no lo que diga la marca guardada: así
        // un contrato pagado entero no se ofrece para cobrar y uno con cuotas por cobrar no se pierde por una marca vieja.
        var sql = $"""
            SELECT TOP 1
                p.PadronId,
                p.EmpresaId,
                p.Puesto,
                p.Reg,
                p.PisoId,
                CASE WHEN p.PisoId IS NOT NULL THEN COALESCE(NULLIF(piso.Nombre, ''), CAST(piso.Numero AS NVARCHAR(50))) ELSE NULLIF(p.PisoTexto, '') END AS PisoNombre,
                p.PisoTexto,
                ISNULL(i.Nombre, p.Nombre) AS Nombre,
                p.Situacion,
                ISNULL(i.Ruc, p.Ruc) AS Ruc,
                ISNULL(i.Dni, p.Dni) AS Dni,
                ISNULL(i.RepresentanteLegal, p.RepresentanteLegal) AS RepresentanteLegal,
                ISNULL(i.Telefono, p.Telefono) AS Telefono,
                ISNULL(i.Celular, p.Celular) AS Celular,
                ISNULL(i.Fax, p.Fax) AS Fax,
                ISNULL(i.Direccion, p.Direccion) AS Direccion,
                p.NumeroPartida,
                p.NumeroCarnet,
                p.Observaciones,
                p.Metraje,
                p.PagoMensual,
                p.FechaInicio,
                p.FechaFin,
                p.NumeroMeses,
                p.Orden,
                p.Moneda,
                p.Libre,
                b.CancelaAlquiler,
                b.CancelaMantenimiento,
                p.Upe,
                p.InquilinoId,
                p.TiendaId,
                p.Activo AS ActivoRaw
            FROM dbo.PadronActivo p WITH (NOLOCK)
            LEFT JOIN dbo.Piso piso WITH (NOLOCK) ON piso.PisoId = p.PisoId
            LEFT JOIN dbo.Inquilino i WITH (NOLOCK) ON i.InquilinoId = p.InquilinoId
            CROSS APPLY (SELECT {SqlBanderas.Alquiler("p", sinBloqueo: true)}       AS CancelaAlquiler,
                                {SqlBanderas.Mantenimiento("p", sinBloqueo: true)}  AS CancelaMantenimiento) b
            WHERE p.EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Puesto, '')))) = @Puesto
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Dni, '')))) = @Dni
              AND UPPER(LTRIM(RTRIM(ISNULL(b.CancelaAlquiler, '')))) = 'PENDIENTE'
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Activo, '')))) NOT IN ('N', '0', 'FALSE')
            ORDER BY p.PadronId;
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Puesto", puesto.Trim().ToUpperInvariant());
        command.Parameters.AddWithValue("@Dni", dni.Trim().ToUpperInvariant());

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (await reader.ReadAsync(cancellationToken))
        {
            return Map(reader);
        }

        return null;
    }

    /// <summary>
    /// Alta de un contrato. Si la tienda ya tiene uno vigente (o uno a futuro), el nuevo es el siguiente: tiene que
    /// empezar cuando termina ese (nunca antes) y queda FUTURO hasta su inicio; si empieza hoy o antes entra ACTUAL
    /// y el anterior pasa a VENCIDO. Antes se creaba un segundo ACTUAL en la misma tienda (QA 123, B-02).
    /// </summary>
    /// <exception cref="ArgumentException">Tienda ocupada y sin fecha de inicio.</exception>
    /// <exception cref="InvalidOperationException">El nuevo se superpone con el vigente.</exception>
    public async Task<AltaContrato> CrearAsync(int empresaId, PadronSaveModel model, CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await EsquemaFase2.AsegurarAsync(connection, cancellationToken);

        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            var puesto = (model.Puesto ?? string.Empty).Trim();
            var pedida = string.IsNullOrWhiteSpace(model.Situacion) ? ContratoSiguiente.Actual : model.Situacion.Trim().ToUpperInvariant();
            var esLibre = pedida == "LIBRE" || string.Equals(model.Nombre?.Trim(), "LIBRE", StringComparison.OrdinalIgnoreCase);

            // FUTURO no se pide: lo decide la fecha de inicio (un FUTURO pedido sin fecha quedaba así para siempre). Un
            // VENCIDO es un contrato pasado que se registra tal cual: no compite con el vigente ni lo cierra.
            var cuidaVigencia = !esLibre && pedida != "VENCIDO" && puesto.Length > 0;
            var situacion = pedida == ContratoSiguiente.Futuro ? ContratoSiguiente.Actual : pedida;

            ContratoDeTienda? vigente = null;
            var cierraAnterior = false;
            if (cuidaVigencia)
            {
                await TomarCandadoAsync(connection, tx, CandadoTienda(empresaId, puesto), cancellationToken);
                vigente = await UltimoContratoDeLaTiendaAsync(connection, tx, empresaId, puesto, excluirPadronId: null, cancellationToken);
            }

            if (vigente is not null)
            {
                if (model.FechaInicio is null)
                {
                    var hasta = vigente.FechaFin is { } f ? $" hasta el {f:dd/MM/yyyy}" : string.Empty;
                    throw new ArgumentException(
                        $"La tienda {puesto} tiene un contrato vigente{hasta}: indique desde qué fecha empieza el contrato nuevo.");
                }

                var motivo = ContratoSiguiente.MotivoSuperposicion(puesto, vigente.FechaFin, vigente.InicioSiguiente, model.FechaInicio.Value);
                if (motivo is not null)
                {
                    throw new ContratoEnConflictoException(motivo);
                }

                (situacion, cierraAnterior) = ContratoSiguiente.EstadoAlCrear(model.FechaInicio.Value, HoraPeru.Hoy());
            }
            else if (cuidaVigencia && model.FechaInicio is { } inicioPedido)
            {
                // Tienda sin contrato vigente: si empieza después de hoy espera como FUTURO y ese día la activación
                // automática lo pasa a ACTUAL. Si naciera ACTUAL, la generación del mes le cobraría antes de empezar.
                situacion = ContratoSiguiente.EstadoAlCrear(inicioPedido, HoraPeru.Hoy()).Situacion;
            }

            await using var command = new SqlCommand(SqlAlta, connection, tx);
            AddUpsertParameters(command, empresaId, model, isUpdate: false);
            command.Parameters["@Situacion"].Value = situacion;
            command.Parameters["@Libre"].Value = (object?)ReglasTiendaLibre.ValorAGuardar(model.Libre, model.Nombre, situacion) ?? DBNull.Value;

            var result = await command.ExecuteScalarAsync(cancellationToken);
            var padronId = result is int id ? id : Convert.ToInt32(result);

            if (vigente is not null && cierraAnterior)
            {
                await CerrarContratoAsync(connection, tx, empresaId, vigente.PadronId, cancellationToken);
            }

            await tx.CommitAsync(cancellationToken);
            return new AltaContrato(padronId, situacion, vigente?.PadronId, vigente?.Reg, vigente?.FechaFin, cierraAnterior, model.FechaInicio);
        }
        catch
        {
            if (tx.Connection is not null)
            {
                await tx.RollbackAsync(cancellationToken);
            }
            throw;
        }
    }

    private const string SqlAlta = """
            -- Reg is the cross-table contract key (Padron ↔ CtaCte ↔ Movimiento ↔ SituacionActual).
            -- FoxPro-imported records already carry a Reg value; new web records get the next
            -- value from the SEQUENCE, which is atomic and never repeats (no race conditions).
            -- NEXT VALUE FOR cannot be used in a subquery (SQL Server restriction),
            -- so we always advance the sequence and discard it when @Reg is already set.
            DECLARE @NextReg int = NEXT VALUE FOR dbo.PadronRegSeq;
            DECLARE @RegValue int = CASE
                WHEN @Reg IS NOT NULL AND @Reg > 0 THEN @Reg
                ELSE @NextReg
            END;
            DECLARE @PadronNewId int;

            INSERT INTO dbo.Padron (
                Puesto,
                PisoId,
                Nombre,
                DNI,
                RUC,
                Direccion,
                Telefono,
                Celular,
                Email,
                Observaciones,
                MontoAlquiler,
                Metraje,
                FechaInicio,
                FechaFin,
                NumeroCarnet,
                Situacion,
                Estado,
                EmpresaId,
                FechaCreacion,
                FechaModificacion,
                Reg,
                NumeroPartida,
                RepresentanteLegal,
                Fax,
                Orden,
                OrdenPuesto,
                MontoTotal,
                MontoBase,
                MontoArbitrios,
                PagoMensual,
                Arbitrio,
                Varios,
                Diferencia,
                NumeroMeses,
                FechaInicioMes,
                Mes,
                Anno,
                Luz,
                LecturaAnterior,
                LecturaActual,
                Consumo,
                MarcaLuz,
                ReciboLuz,
                LecturaAnterior1,
                LecturaActual1,
                ConsumoAgua,
                CargoFijo,
                Redondeo,
                TotalFactura,
                CancelaAlquiler,
                CancelaMantenimiento,
                Marca,
                Activo,
                Moneda,
                Libre,
                Upe,
                Observaciones1,
                PisoTexto,
                TiendaId,
                InquilinoId,
                EstadoContrato
            )
            VALUES (
                @Puesto,
                @PisoId,
                @Nombre,
                @Dni,
                @Ruc,
                @Direccion,
                @Telefono,
                @Celular,
                @Email,
                @Observaciones,
                @MontoAlquiler,
                @Metraje,
                @FechaInicio,
                @FechaFin,
                @NumeroCarnet,
                @Situacion,
                @Estado,
                @EmpresaId,
                @FechaCreacion,
                @FechaModificacion,
                @RegValue,
                @NumeroPartida,
                @RepresentanteLegal,
                @Fax,
                @Orden,
                @OrdenPuesto,
                @MontoTotal,
                @MontoBase,
                @MontoArbitrios,
                @PagoMensual,
                @Arbitrio,
                @Varios,
                @Diferencia,
                @NumeroMeses,
                @FechaInicioMes,
                @Mes,
                @Anno,
                @Luz,
                @LecturaAnterior,
                @LecturaActual,
                @Consumo,
                @MarcaLuz,
                @ReciboLuz,
                @LecturaAnterior1,
                @LecturaActual1,
                @ConsumoAgua,
                @CargoFijo,
                @Redondeo,
                @TotalFactura,
                @CancelaAlquiler,
                @CancelaMantenimiento,
                @Marca,
                @Activo,
                @Moneda,
                @Libre,
                @Upe,
                @Observaciones1,
                @PisoTexto,
                @TiendaId,
                @InquilinoId,
                'ACTIVO'
            );
            SET @PadronNewId = SCOPE_IDENTITY();

            -- Crear fila inicial en SituacionActual para contratos nuevos con monto definido.
            -- Sin esta fila, ActualizarSituacionActualAsync no puede actualizar el saldo
            -- y el check de CANCELADO nunca encuentra la fila (SaldoDolares no existe = 0 filas).
            IF @PagoMensual IS NOT NULL AND @PagoMensual > 0
               AND @NumeroMeses IS NOT NULL AND @NumeroMeses > 0
            BEGIN
                DECLARE @TotalAlq decimal(18,4) = @PagoMensual * @NumeroMeses;
                IF NOT EXISTS (
                    SELECT 1 FROM dbo.SituacionActual
                    WHERE EmpresaId = @EmpresaId
                      AND LTRIM(RTRIM(Tienda)) = LTRIM(RTRIM(@Puesto))
                      AND Reg = @RegValue
                )
                BEGIN
                    INSERT INTO dbo.SituacionActual
                        (EmpresaId, Tienda, Reg, Nombre,
                         FechaInicio, FechaFin, Meses, Mensual,
                         TotalDolares, TotalSoles,
                         ACuenta,
                         SaldoDolares, SaldoSoles,
                         Area, R1, R2, R3, R3Soles, R3Dolares, Periodo,
                         Situacion, Estado, CreatedAt)
                    VALUES
                        (@EmpresaId, @Puesto, ISNULL(@RegValue, 0), @Nombre,
                         @FechaInicio, @FechaFin, ISNULL(@NumeroMeses, 0), @PagoMensual,
                         CASE WHEN UPPER(ISNULL(@Moneda,'')) = 'DOLARES' THEN @TotalAlq ELSE 0 END,
                         CASE WHEN UPPER(ISNULL(@Moneda,'')) <> 'DOLARES' THEN @TotalAlq ELSE 0 END,
                         0,
                         CASE WHEN UPPER(ISNULL(@Moneda,'')) = 'DOLARES' THEN @TotalAlq ELSE 0 END,
                         CASE WHEN UPPER(ISNULL(@Moneda,'')) <> 'DOLARES' THEN @TotalAlq ELSE 0 END,
                         0, 0, 0, 0, 0, 0, 0,
                         'ACTUAL', 'SALDO', GETDATE());
                END
            END

            SELECT @PadronNewId;
            """;

    /// <summary>
    /// Contrato de una tienda que manda para el siguiente: el vigente o el a futuro que termina último.
    /// <paramref name="InicioSiguiente"/> es su primer día libre (<see cref="ContratoSiguiente.FinExclusivo"/>).
    /// </summary>
    private sealed record ContratoDeTienda(
        int PadronId, int? Reg, DateTime? FechaInicio, DateTime? FechaFin, string Situacion, DateTime? InicioSiguiente);

    private static string CandadoTienda(int empresaId, string puesto) => $"contrato:{empresaId}:{puesto.Trim().ToUpperInvariant()}";

    /// <summary>La misma ampliación repetida antes de estos segundos se toma por un doble envío.</summary>
    private const int SegundosDobleEnvio = 20;

    /// <summary>
    /// <see cref="ContratoSiguiente.FinExclusivo"/> en SQL para el contrato con alias <paramref name="alias"/>: el mayor
    /// entre su fin y su inicio + plazo (con un plazo creíble), como <c>date</c>.
    /// </summary>
    private static string FinExclusivoSql(string alias) => $"""
        CASE WHEN {alias}.FechaInicio IS NULL OR {alias}.FechaInicio >= '9000-01-01'
                  OR ISNULL({alias}.NumeroMeses, 0) < 1 OR {alias}.NumeroMeses > {ContratoSiguiente.MesesCreibles}
                  THEN CAST({alias}.FechaFin AS date)
             WHEN {alias}.FechaFin IS NULL
                  OR DATEADD(month, CAST({alias}.NumeroMeses AS int), CAST({alias}.FechaInicio AS date)) > CAST({alias}.FechaFin AS date)
                  THEN DATEADD(month, CAST({alias}.NumeroMeses AS int), CAST({alias}.FechaInicio AS date))
             ELSE CAST({alias}.FechaFin AS date) END
        """;

    /// <summary>Lee PadronId, Reg, FechaInicio, FechaFin, Situacion e InicioSiguiente, en ese orden.</summary>
    private static ContratoDeTienda LeerContratoDeTienda(SqlDataReader r) => new(
        r.GetInt32(0),
        r.IsDBNull(1) ? null : r.GetInt32(1),
        r.IsDBNull(2) ? null : r.GetDateTime(2),
        r.IsDBNull(3) ? null : r.GetDateTime(3),
        r.GetString(4),
        r.IsDBNull(5) ? null : r.GetDateTime(5));

    /// <summary>
    /// El contrato vigente (ACTUAL) o a futuro (FUTURO) de la tienda que termina último: el siguiente tiene que
    /// empezar cuando termine ese. Los LIBRE, dados de baja (Activo N) y borrados no cuentan.
    /// </summary>
    private static async Task<ContratoDeTienda?> UltimoContratoDeLaTiendaAsync(
        SqlConnection connection, SqlTransaction tx, int empresaId, string puesto, int? excluirPadronId, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT TOP 1 p.PadronId, p.Reg, p.FechaInicio, p.FechaFin, UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))), x.InicioSiguiente
            FROM dbo.Padron p WITH (UPDLOCK, ROWLOCK)
            CROSS APPLY (SELECT {FinExclusivoSql("p")} AS InicioSiguiente) x
            WHERE p.EmpresaId = @EmpresaId
              AND p.BorradoLogico = 0
              AND ISNULL(p.Activo, '') <> 'N'
              AND LTRIM(RTRIM(p.Puesto)) = @Puesto
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Nombre, '')))) <> 'LIBRE'
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) IN ('ACTUAL', 'FUTURO')
              AND (@Excluir IS NULL OR p.PadronId <> @Excluir)
            ORDER BY CASE WHEN x.InicioSiguiente IS NULL THEN 0 ELSE 1 END, x.InicioSiguiente DESC, p.PadronId DESC;
            """, connection, tx);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Puesto", puesto.Trim());
        cmd.Parameters.AddWithValue("@Excluir", (object?)excluirPadronId ?? DBNull.Value);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? LeerContratoDeTienda(r) : null;
    }

    /// <summary>El contrato termina: VENCIDO pero activo, para seguir cobrándole lo que deba.</summary>
    private static async Task CerrarContratoAsync(SqlConnection connection, SqlTransaction tx, int empresaId, int padronId, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            UPDATE dbo.Padron
            SET Situacion = 'VENCIDO',
                EstadoContrato = 'VENCIDO',
                FechaModificacion = SYSDATETIME()
            WHERE PadronId = @PadronId AND EmpresaId = @EmpresaId;
            """, connection, tx);
        cmd.Parameters.AddWithValue("@PadronId", padronId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Un solo cambio de contratos por tienda a la vez (alta, renovación, ampliación): sin esto dos personas podían
    /// crear a la vez dos contratos siguientes para la misma tienda.
    /// </summary>
    private static async Task TomarCandadoAsync(SqlConnection conn, SqlTransaction tx, string recurso, CancellationToken ct)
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
            throw new ContratoEnConflictoException(
                "Otra persona está guardando un contrato de esta tienda. Inténtelo de nuevo en unos segundos.");
    }

    public async Task<bool> ActualizarAsync(int empresaId, int padronId, PadronSaveModel model, CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE dbo.Padron
            SET
                Puesto = @Puesto,
                PisoId = @PisoId,
                PisoTexto = @PisoTexto,
                Nombre = @Nombre,
                DNI = @Dni,
                RUC = @Ruc,
                Direccion = @Direccion,
                Telefono = @Telefono,
                Celular = @Celular,
                Email = @Email,
                Observaciones = @Observaciones,
                NumeroPartida = @NumeroPartida,
                NumeroCarnet = @NumeroCarnet,
                RepresentanteLegal = @RepresentanteLegal,
                Fax = @Fax,
                Reg = ISNULL(@Reg, Reg),
                Orden = @Orden,
                OrdenPuesto = @OrdenPuesto,
                Metraje = @Metraje,
                FechaInicio = @FechaInicio,
                FechaFin = @FechaFin,
                NumeroMeses = @NumeroMeses,
                Moneda = @Moneda,
                Libre = @Libre,
                Situacion = @Situacion,
                EstadoContrato = CASE WHEN @Situacion IN ('ACTUAL', 'FUTURO') THEN 'ACTIVO'
                                      WHEN @Situacion = 'VENCIDO' THEN 'VENCIDO'
                                      ELSE 'LIBRE' END,
                MontoAlquiler = @MontoAlquiler,
                PagoMensual = @PagoMensual,
                CancelaAlquiler = @CancelaAlquiler,
                CancelaMantenimiento = @CancelaMantenimiento,
                Upe = @Upe,
                Activo = @Activo,
                TiendaId = @TiendaId,
                FechaModificacion = @FechaModificacion,
                InquilinoId = @InquilinoId
            WHERE PadronId = @PadronId AND EmpresaId = @EmpresaId;
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            // S-32: si otra persona lo cambió desde que se abrió la ficha, no se pisa.
            await ControlDeVersion.ComprobarAsync(
                connection, tx, "Padron", "PadronId", padronId, empresaId, model.Version, "este contrato", cancellationToken);

            var puesto = (model.Puesto ?? string.Empty).Trim();
            var pedida = (model.Situacion ?? string.Empty).Trim().ToUpperInvariant();
            var situacion = model.Situacion;
            if (CuidaVigencia(puesto, model.Nombre, model.Activo, pedida))
            {
                await TomarCandadoAsync(connection, tx, CandadoTienda(empresaId, puesto), cancellationToken);
                var guardado = await LeerContratoAsync(connection, tx, empresaId, padronId, cancellationToken);
                if (guardado is null)
                {
                    return false;
                }

                situacion = await SituacionQueQuedaAsync(
                    connection, tx, empresaId, padronId, guardado, puesto, pedida, model.FechaInicio, model.FechaFin,
                    PlazoCreible(model.NumeroMeses), cancellationToken);
            }

            await using var command = new SqlCommand(sql, connection, tx);
            AddUpsertParameters(command, empresaId, model, isUpdate: true);
            command.Parameters.AddWithValue("@PadronId", padronId);
            command.Parameters["@Situacion"].Value = (object?)situacion ?? DBNull.Value;
            command.Parameters["@Libre"].Value = (object?)ReglasTiendaLibre.ValorAGuardar(model.Libre, model.Nombre, situacion) ?? DBNull.Value;

            var rows = await command.ExecuteNonQueryAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return rows > 0;
        }
        catch
        {
            if (tx.Connection is not null)
            {
                await tx.RollbackAsync(cancellationToken);
            }
            throw;
        }
    }

    /// <summary>Solo un contrato con inquilino, activo, de una tienda y que queda vigente o a futuro necesita la regla.</summary>
    private static bool CuidaVigencia(string puesto, string? nombre, string? activo, string situacionPedida)
        => puesto.Length > 0
           && (situacionPedida is "ACTUAL" or ContratoSiguiente.Futuro)
           && !string.Equals(nombre?.Trim(), "LIBRE", StringComparison.OrdinalIgnoreCase)
           && !string.Equals(activo?.Trim(), "N", StringComparison.OrdinalIgnoreCase);

    /// <summary>Cómo está guardado el contrato antes de editarlo.</summary>
    private sealed record ContratoGuardado(
        string Puesto, string Situacion, DateTime? FechaInicio, DateTime? FechaFin, string Nombre, string? Activo, int NumeroMeses);

    /// <summary>El plazo en meses si es creíble (1 a 1200); si no, 0 (sin plazo).</summary>
    private static int PlazoCreible(decimal? meses)
        => meses is { } m && m >= ContratoSiguiente.MesesMinimos && m <= ContratoSiguiente.MesesCreibles ? (int)m : 0;

    private static async Task<ContratoGuardado?> LeerContratoAsync(
        SqlConnection connection, SqlTransaction tx, int empresaId, int padronId, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT LTRIM(RTRIM(ISNULL(Puesto, ''))), UPPER(LTRIM(RTRIM(ISNULL(Situacion, '')))), FechaInicio, FechaFin,
                   LTRIM(RTRIM(ISNULL(Nombre, ''))), NULLIF(LTRIM(RTRIM(Activo)), ''), NumeroMeses
            FROM dbo.Padron WITH (UPDLOCK, ROWLOCK)
            WHERE PadronId = @PadronId AND EmpresaId = @EmpresaId AND BorradoLogico = 0;
            """, connection, tx);
        cmd.Parameters.AddWithValue("@PadronId", padronId);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
        {
            return null;
        }

        return new ContratoGuardado(
            r.GetString(0), r.GetString(1),
            r.IsDBNull(2) ? null : r.GetDateTime(2), r.IsDBNull(3) ? null : r.GetDateTime(3),
            r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5),
            PlazoCreible(r.IsDBNull(6) ? null : r.GetDecimal(6)));
    }

    /// <summary>
    /// Al editar un contrato o cambiar su situación se cuida lo mismo que en el alta: en una tienda no se cruzan las
    /// fechas de dos contratos vigentes o a futuro (contando hasta su primer día libre,
    /// <see cref="ContratoSiguiente.FinExclusivo"/>), ni hay dos ACTUAL a la vez. Un contrato que empieza después de
    /// hoy queda FUTURO hasta su inicio, haya o no otro vigente; si su inicio ya llegó pasa a ACTUAL y deja VENCIDO al
    /// anterior. Si no cambian la tienda, las fechas, el plazo (hasta dónde llega el contrato) ni la situación, no se
    /// revisa nada (para no trabar la edición de datos antiguos).
    /// </summary>
    /// <returns>La situación con que queda el contrato.</returns>
    /// <exception cref="InvalidOperationException">El cambio dejaría dos contratos cruzados o dos vigentes.</exception>
    private static async Task<string> SituacionQueQuedaAsync(
        SqlConnection connection, SqlTransaction tx, int empresaId, int padronId, ContratoGuardado guardado,
        string puesto, string pedida, DateTime? inicio, DateTime? fin, int meses, CancellationToken ct)
    {
        // El plazo también cuenta: 18 → 24 meses con las mismas fechas corre el primer día libre del contrato y antes
        // pasaba sin mirar si chocaba con el contrato siguiente (B-37).
        var mismoPuesto = string.Equals(guardado.Puesto, puesto, StringComparison.OrdinalIgnoreCase);
        if (mismoPuesto && guardado.Situacion == pedida
            && guardado.FechaInicio?.Date == inicio?.Date && guardado.FechaFin?.Date == fin?.Date
            && ContratoSiguiente.FinExclusivo(guardado.FechaInicio, guardado.NumeroMeses, guardado.FechaFin)
               == ContratoSiguiente.FinExclusivo(inicio, meses, fin))
        {
            return pedida;
        }

        await using (var cmd = new SqlCommand($"""
            SELECT TOP 1 p.Reg, p.FechaInicio, p.FechaFin, UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))), x.InicioSiguiente
            FROM dbo.Padron p WITH (UPDLOCK, ROWLOCK)
            CROSS APPLY (SELECT {FinExclusivoSql("p")} AS InicioSiguiente) x
            WHERE p.EmpresaId = @EmpresaId
              AND p.BorradoLogico = 0
              AND ISNULL(p.Activo, '') <> 'N'
              AND LTRIM(RTRIM(p.Puesto)) = @Puesto
              AND p.PadronId <> @PadronId
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Nombre, '')))) <> 'LIBRE'
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) IN ('ACTUAL', 'FUTURO')
              AND (p.FechaInicio IS NULL OR @FinExclusivo IS NULL OR CAST(p.FechaInicio AS date) < @FinExclusivo)
              AND (x.InicioSiguiente IS NULL OR @Inicio IS NULL OR x.InicioSiguiente > @Inicio)
            ORDER BY p.FechaInicio;
            """, connection, tx))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@PadronId", padronId);
            cmd.Parameters.AddWithValue("@Puesto", puesto);
            cmd.Parameters.Add("@Inicio", System.Data.SqlDbType.Date).Value = (object?)inicio?.Date ?? DBNull.Value;
            cmd.Parameters.Add("@FinExclusivo", System.Data.SqlDbType.Date).Value =
                (object?)ContratoSiguiente.FinExclusivo(inicio, meses, fin) ?? DBNull.Value;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                var reg = r.IsDBNull(0) ? "sin Reg" : r.GetInt32(0).ToString();
                var desde = r.IsDBNull(1) ? "sin inicio" : r.GetDateTime(1).ToString("dd/MM/yyyy");
                var hasta = r.IsDBNull(2) ? "sin fin" : r.GetDateTime(2).ToString("dd/MM/yyyy");
                // Si el otro empezó antes, se dice desde cuándo puede empezar este (con fin «último día», el día siguiente).
                var libreDesde = !r.IsDBNull(1) && !r.IsDBNull(4) && inicio is { } i && r.GetDateTime(1).Date < i.Date
                    ? $"; este puede empezar desde el {r.GetDateTime(4):dd/MM/yyyy}"
                    : string.Empty;
                throw new ContratoEnConflictoException(
                    $"Las fechas se cruzan con las del contrato Reg {reg} de la tienda {puesto} ({desde} – {hasta}, {r.GetString(3)}{libreDesde}): " +
                    "un contrato tiene que empezar cuando termina el otro. Para sumar meses al vigente use «Ampliar o renovar» → «Ampliar este contrato (adenda)».");
            }
        }

        var otroActual = await OtroActualDeLaTiendaAsync(connection, tx, empresaId, puesto, padronId, ct);
        var esFuturo = pedida == ContratoSiguiente.Futuro || guardado.Situacion == ContratoSiguiente.Futuro;
        if (esFuturo && inicio is null)
        {
            throw new InvalidOperationException("Indique desde qué fecha empieza el contrato a futuro.");
        }

        // Empieza después de hoy: espera como FUTURO aunque la tienda no tenga otro vigente (si quedara ACTUAL, la
        // generación del mes le cobraría antes de empezar). Ese día lo pasa a ACTUAL la activación automática.
        if (inicio is { } inicioFuturo && inicioFuturo.Date > HoraPeru.Hoy())
        {
            if (pedida == ContratoSiguiente.Actual && guardado.Situacion != ContratoSiguiente.Actual)
            {
                throw new ContratoEnConflictoException(
                    $"El contrato empieza el {inicioFuturo:dd/MM/yyyy}: hasta entonces no puede estar vigente. Queda a futuro y ese " +
                    "día pasa solo a ACTUAL; si tiene que empezar antes, cambie su fecha de inicio.");
            }

            if (otroActual is not null && !(otroActual.InicioSiguiente is { } libreOtro && libreOtro <= inicioFuturo.Date))
            {
                throw new ContratoEnConflictoException(YaTieneVigente(puesto, otroActual));
            }

            return ContratoSiguiente.Futuro;
        }

        if (esFuturo)
        {
            if (otroActual is null)
            {
                // Sin otro vigente en la tienda, este es el vigente.
                return ContratoSiguiente.Actual;
            }

            if (otroActual.InicioSiguiente is { } libreAnterior && libreAnterior <= inicio!.Value.Date)
            {
                // Su inicio ya llegó: entra y cierra al anterior, como la activación automática.
                await CerrarContratoAsync(connection, tx, empresaId, otroActual.PadronId, ct);
                return ContratoSiguiente.Actual;
            }

            throw new ContratoEnConflictoException(YaTieneVigente(puesto, otroActual));
        }

        if (otroActual is not null && (guardado.Situacion != ContratoSiguiente.Actual || !mismoPuesto))
        {
            throw new ContratoEnConflictoException(YaTieneVigente(puesto, otroActual));
        }

        return ContratoSiguiente.Actual;
    }

    private static string YaTieneVigente(string puesto, ContratoDeTienda otro)
        => $"La tienda {puesto} ya tiene un contrato vigente (Reg {otro.Reg?.ToString() ?? "sin Reg"}" +
           $"{(otro.FechaFin is { } f ? $", hasta el {f:dd/MM/yyyy}" : string.Empty)}): no puede haber dos ACTUAL a la vez. " +
           "Para el contrato siguiente use «Renovar» o regístrelo para que empiece cuando termine el vigente" +
           $"{(otro.InicioSiguiente is { } libre ? $" (desde el {libre:dd/MM/yyyy})" : string.Empty)}.";

    /// <summary>Otro contrato ACTUAL de la tienda (el que termina último), sin contar el que se edita.</summary>
    private static async Task<ContratoDeTienda?> OtroActualDeLaTiendaAsync(
        SqlConnection connection, SqlTransaction tx, int empresaId, string puesto, int padronId, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT TOP 1 p.PadronId, p.Reg, p.FechaInicio, p.FechaFin, UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))), x.InicioSiguiente
            FROM dbo.Padron p WITH (UPDLOCK, ROWLOCK)
            CROSS APPLY (SELECT {FinExclusivoSql("p")} AS InicioSiguiente) x
            WHERE p.EmpresaId = @EmpresaId
              AND p.BorradoLogico = 0
              AND ISNULL(p.Activo, '') <> 'N'
              AND LTRIM(RTRIM(p.Puesto)) = @Puesto
              AND p.PadronId <> @PadronId
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Nombre, '')))) <> 'LIBRE'
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) = 'ACTUAL'
            ORDER BY CASE WHEN x.InicioSiguiente IS NULL THEN 0 ELSE 1 END, x.InicioSiguiente DESC, p.PadronId DESC;
            """, connection, tx);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Puesto", puesto);
        cmd.Parameters.AddWithValue("@PadronId", padronId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? LeerContratoDeTienda(r) : null;
    }

    public async Task<bool> ActualizarPagoMensualPorTiendaIdAsync(int empresaId, int tiendaId, decimal? pagoMensual, string? moneda, CancellationToken cancellationToken = default)
    {
        // Only seed rows that have no custom per-assignment price yet.
        // A Padron entry with PagoMensual > 0 was explicitly set for that contract
        // and must not be overwritten by changes in the maintenance module.
        const string sql = """
            UPDATE dbo.Padron
            SET PagoMensual = @PagoMensual,
                Moneda = @Moneda
            WHERE EmpresaId = @EmpresaId
              AND TiendaId = @TiendaId
              AND (PagoMensual IS NULL OR PagoMensual = 0);
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@TiendaId", tiendaId);
        command.Parameters.AddWithValue("@PagoMensual", (object?)pagoMensual ?? DBNull.Value);
        command.Parameters.AddWithValue("@Moneda", (object?)moneda ?? DBNull.Value);

        var rows = await command.ExecuteNonQueryAsync(cancellationToken);
        return rows > 0;
    }

    // ── N-01: anular un contrato ─────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Lo que pasaría si se anula el contrato: las cuotas y cargos pendientes que se quitarían, los cobros que lo
    /// impiden y qué queda de la tienda. null si el contrato no existe.
    /// </summary>
    public async Task<ResumenAnulacionContrato?> ObtenerResumenAnulacionAsync(
        int empresaId, int padronId, CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await EsquemaFase2.AsegurarAsync(connection, cancellationToken);
        await EsquemaDescuentos.AsegurarAsync(connection, cancellationToken);
        return await LeerResumenAnulacionAsync(connection, null, empresaId, padronId, bloquear: false, cancellationToken);
    }

    /// <summary>
    /// Anula el contrato en un solo paso: quita sus cuotas y cargos pendientes, lo da de baja (ANULADO) y deja el
    /// registro de quién, cuándo y por qué, con el detalle de lo que se quitó. Si tiene cobros, pagos a cuenta o
    /// descuentos no se anula. Va bajo el candado de la tienda, como el alta y la renovación.
    /// </summary>
    /// <exception cref="ContratoNoAnulableException">Tiene cobros o ya está anulado.</exception>
    public async Task<AnulacionRealizada?> AnularAsync(
        int empresaId, int padronId, string motivo, string? usuario, CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await EsquemaFase2.AsegurarAsync(connection, cancellationToken);
        await EsquemaDescuentos.AsegurarAsync(connection, cancellationToken);

        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            // El candado se toma por tienda: hay que saber cuál es antes de leer el resto.
            string? puesto;
            await using (var cmd = new SqlCommand(
                "SELECT LTRIM(RTRIM(ISNULL(Puesto, ''))) FROM dbo.Padron WHERE PadronId = @PadronId AND EmpresaId = @EmpresaId;",
                connection, tx))
            {
                cmd.Parameters.AddWithValue("@PadronId", padronId);
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                puesto = await cmd.ExecuteScalarAsync(cancellationToken) as string;
            }

            if (puesto is null)
            {
                await tx.RollbackAsync(cancellationToken);
                return null;
            }

            if (puesto.Length > 0)
            {
                await TomarCandadoAsync(connection, tx, CandadoTienda(empresaId, puesto), cancellationToken);
            }

            var resumen = await LeerResumenAnulacionAsync(connection, tx, empresaId, padronId, bloquear: true, cancellationToken);
            if (resumen is null)
            {
                await tx.RollbackAsync(cancellationToken);
                return null;
            }

            var evaluacion = ReglasAnulacionContrato.Evaluar(resumen);
            if (!evaluacion.PuedeAnular)
            {
                throw new ContratoNoAnulableException("No se anuló nada. " + string.Join(" ", evaluacion.Impedimentos));
            }

            // 1. Las cuotas pendientes (con las de mantenimiento enlazadas a los cargos de la cuenta corriente).
            const int PorLote = 400;
            var cuotaIds = resumen.Cuotas.Select(c => c.MovimientoId).Distinct().ToList();
            for (var i = 0; i < cuotaIds.Count; i += PorLote)
            {
                var lote = cuotaIds.Skip(i).Take(PorLote).ToList();
                var parametros = lote.Select((_, n) => $"@C{n}").ToArray();
                await using var borrar = new SqlCommand($"""
                    DELETE FROM dbo.Movimiento
                    WHERE EmpresaId = @EmpresaId
                      AND MovimientoId IN ({string.Join(',', parametros)})
                      AND Op = 'I' AND Serie IS NULL AND ISNULL(Estado, 0) = 0
                      AND NULLIF(LTRIM(RTRIM(ISNULL(Recibo, ''))), '') IS NULL;
                    """, connection, tx);
                borrar.Parameters.AddWithValue("@EmpresaId", empresaId);
                for (var n = 0; n < lote.Count; n++) borrar.Parameters.AddWithValue(parametros[n], lote[n]);
                if (await borrar.ExecuteNonQueryAsync(cancellationToken) != lote.Count)
                {
                    throw new ContratoNoAnulableException("El contrato cambió mientras se anulaba (alguien cobró o cambió una cuota). Vuelva a abrirlo.");
                }
            }

            // 2. Los cargos de la cuenta corriente que ya no tienen contrato.
            var cargoIds = resumen.CargosCuentaCorriente.ToList();
            for (var i = 0; i < cargoIds.Count; i += PorLote)
            {
                var lote = cargoIds.Skip(i).Take(PorLote).ToList();
                var parametros = lote.Select((_, n) => $"@G{n}").ToArray();
                await using var borrar = new SqlCommand(
                    $"DELETE FROM dbo.CtaCte WHERE EmpresaId = @EmpresaId AND CtaCteId IN ({string.Join(',', parametros)});", connection, tx);
                borrar.Parameters.AddWithValue("@EmpresaId", empresaId);
                for (var n = 0; n < lote.Count; n++) borrar.Parameters.AddWithValue(parametros[n], lote[n]);
                await borrar.ExecuteNonQueryAsync(cancellationToken);
            }

            // 3. Su fila de Situación Actual y la renovación que lo originó (para poder renovar de nuevo al anterior).
            if (resumen.Reg is { } reg)
            {
                await using var situacion = new SqlCommand("""
                    DELETE FROM dbo.SituacionActual
                    WHERE EmpresaId = @EmpresaId AND LTRIM(RTRIM(Tienda)) = @Puesto AND Reg = @Reg;
                    """, connection, tx);
                situacion.Parameters.AddWithValue("@EmpresaId", empresaId);
                situacion.Parameters.AddWithValue("@Puesto", puesto);
                situacion.Parameters.AddWithValue("@Reg", reg);
                await situacion.ExecuteNonQueryAsync(cancellationToken);
            }

            await using (var renovacion = new SqlCommand(
                "DELETE FROM dbo.ContratoRenovacion WHERE EmpresaId = @EmpresaId AND PadronNuevoId = @PadronId;", connection, tx))
            {
                renovacion.Parameters.AddWithValue("@EmpresaId", empresaId);
                renovacion.Parameters.AddWithValue("@PadronId", padronId);
                await renovacion.ExecuteNonQueryAsync(cancellationToken);
            }

            // 4. El contrato: dado de baja y marcado ANULADO. El registro conserva lo que era y lo que se quitó.
            await using (var baja = new SqlCommand("""
                UPDATE dbo.Padron
                SET BorradoLogico     = 1,
                    FechaBorrado      = GETUTCDATE(),
                    Situacion         = 'ANULADO',
                    EstadoContrato    = 'ANULADO',
                    FechaModificacion = SYSDATETIME()
                WHERE PadronId = @PadronId AND EmpresaId = @EmpresaId;
                """, connection, tx))
            {
                baja.Parameters.AddWithValue("@PadronId", padronId);
                baja.Parameters.AddWithValue("@EmpresaId", empresaId);
                await baja.ExecuteNonQueryAsync(cancellationToken);
            }

            var soles = resumen.Cuotas.Where(c => !Monedas.EsDolares(c.Moneda)).Sum(c => c.Importe);
            var dolares = resumen.Cuotas.Where(c => Monedas.EsDolares(c.Moneda)).Sum(c => c.Importe);
            var detalle = System.Text.Json.JsonSerializer.Serialize(new
            {
                cuotas = resumen.Cuotas.Select(c => new { c.MovimientoId, c.Grupo, c.Mes, c.Anno, c.Importe, c.Moneda }),
                cargosCuentaCorriente = cargoIds,
                renovadoDe = resumen.RegRenovadoDe,
                adendas = resumen.Adendas,
            });

            await using (var registro = new SqlCommand("""
                INSERT INTO dbo.ContratoAnulacion
                    (EmpresaId, PadronId, Reg, Tienda, Inquilino, SituacionAnterior, FechaInicio, FechaFin, PagoMensual, Moneda,
                     Motivo, CuotasQuitadas, CargosQuitados, TotalSoles, TotalDolares, Detalle, Usuario)
                VALUES
                    (@EmpresaId, @PadronId, @Reg, @Tienda, @Inquilino, @Situacion, @Inicio, @Fin, @Pago, @Moneda,
                     @Motivo, @Cuotas, @Cargos, @Soles, @Dolares, @Detalle, @Usuario);
                """, connection, tx))
            {
                registro.Parameters.AddWithValue("@EmpresaId", empresaId);
                registro.Parameters.AddWithValue("@PadronId", padronId);
                registro.Parameters.AddWithValue("@Reg", (object?)resumen.Reg ?? DBNull.Value);
                registro.Parameters.AddWithValue("@Tienda", Corto(resumen.Tienda, 40));
                registro.Parameters.AddWithValue("@Inquilino", (object?)Corto(resumen.Inquilino, 200) ?? DBNull.Value);
                registro.Parameters.AddWithValue("@Situacion", (object?)Corto(resumen.Situacion, 20) ?? DBNull.Value);
                registro.Parameters.Add("@Inicio", System.Data.SqlDbType.Date).Value = (object?)resumen.FechaInicio?.Date ?? DBNull.Value;
                registro.Parameters.Add("@Fin", System.Data.SqlDbType.Date).Value = (object?)resumen.FechaFin?.Date ?? DBNull.Value;
                registro.Parameters.AddWithValue("@Pago", resumen.PagoMensual);
                registro.Parameters.AddWithValue("@Moneda", (object?)Corto(resumen.Moneda, 20) ?? DBNull.Value);
                registro.Parameters.AddWithValue("@Motivo", Corto(motivo, 400)!);
                registro.Parameters.AddWithValue("@Cuotas", resumen.Cuotas.Count);
                registro.Parameters.AddWithValue("@Cargos", cargoIds.Count);
                registro.Parameters.AddWithValue("@Soles", soles);
                registro.Parameters.AddWithValue("@Dolares", dolares);
                registro.Parameters.AddWithValue("@Detalle", detalle);
                registro.Parameters.AddWithValue("@Usuario", (object?)Corto(usuario, 100) ?? DBNull.Value);
                await registro.ExecuteNonQueryAsync(cancellationToken);
            }

            await tx.CommitAsync(cancellationToken);
            return new AnulacionRealizada(padronId, resumen.Reg, resumen.Tienda, resumen.Cuotas.Count, cargoIds.Count, soles, dolares);
        }
        catch
        {
            if (tx.Connection is not null)
            {
                await tx.RollbackAsync(cancellationToken);
            }

            throw;
        }
    }

    private static string? Corto(string? texto, int largo)
    {
        var limpio = texto?.Trim();
        if (string.IsNullOrEmpty(limpio)) return null;
        return limpio.Length <= largo ? limpio : limpio[..largo];
    }

    /// <summary>Cuotas pendientes de un contrato: sin recibo, sin pagos a cuenta y sin descuentos.</summary>
    private const string FiltroCuotaPendiente = """
        m.EmpresaId = @EmpresaId AND m.Op = 'I' AND m.Serie IS NULL AND m.Mes IS NOT NULL
        AND NULLIF(LTRIM(RTRIM(ISNULL(m.Recibo, ''))), '') IS NULL
        AND ISNULL(m.Estado, 0) = 0 AND m.FechaAnu IS NULL
        """;

    private const string ExistePagoACuenta = """
        EXISTS (SELECT 1 FROM dbo.PagoCuota pc WHERE pc.EmpresaId = m.EmpresaId AND pc.CuotaId = m.MovimientoId AND pc.Anulado = 0)
        """;

    private const string ExisteDescuento = """
        EXISTS (SELECT 1 FROM dbo.DescuentoCuota dc WHERE dc.EmpresaId = m.EmpresaId AND dc.CuotaId = m.MovimientoId AND dc.Anulado = 0)
        """;

    private static async Task<ResumenAnulacionContrato?> LeerResumenAnulacionAsync(
        SqlConnection conn, SqlTransaction? tx, int empresaId, int padronId, bool bloquear, CancellationToken ct)
    {
        var hint = bloquear ? " WITH (UPDLOCK, ROWLOCK)" : string.Empty;

        // 1. El contrato.
        int? reg;
        string puesto, inquilino, situacion, moneda;
        DateTime? inicio, fin;
        decimal pago;
        bool anulado;
        await using (var cmd = new SqlCommand($"""
            SELECT p.Reg, LTRIM(RTRIM(ISNULL(p.Puesto, ''))),
                   ISNULL(NULLIF(LTRIM(RTRIM(i.Nombre)), ''), LTRIM(RTRIM(ISNULL(p.Nombre, '')))),
                   UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))), p.FechaInicio, p.FechaFin,
                   ISNULL(p.PagoMensual, 0), ISNULL(p.Moneda, ''), CAST(ISNULL(p.BorradoLogico, 0) AS bit)
            FROM dbo.Padron p{hint}
            LEFT JOIN dbo.Inquilino i ON i.InquilinoId = p.InquilinoId
            WHERE p.PadronId = @PadronId AND p.EmpresaId = @EmpresaId;
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("@PadronId", padronId);
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            reg = r.IsDBNull(0) ? null : r.GetInt32(0);
            puesto = r.GetString(1);
            inquilino = r.GetString(2);
            situacion = r.GetString(3);
            inicio = r.IsDBNull(4) ? null : r.GetDateTime(4);
            fin = r.IsDBNull(5) ? null : r.GetDateTime(5);
            pago = r.GetDecimal(6);
            moneda = r.GetString(7);
            anulado = r.GetBoolean(8);
        }

        var cuotas = new List<CuotaPorQuitar>();
        var cargos = new List<int>();
        int recibos = 0, cobradas = 0, conPago = 0, conDescuento = 0;
        decimal recibosSoles = 0m, recibosDolares = 0m;

        if (reg is { } contratoReg)
        {
            // 2. Cuotas pendientes del contrato (clave: tienda + Reg).
            await using (var cmd = new SqlCommand($"""
                SELECT m.MovimientoId, ISNULL(m.Grupo, ''), TRY_CAST(m.Mes AS int), m.Anno, {SqlMontos.Cuota("m")}, m.Moneda
                FROM dbo.Movimiento m{hint}
                WHERE {FiltroCuotaPendiente}
                  AND LTRIM(RTRIM(ISNULL(m.Codigo, ''))) = @Puesto AND m.Reg = @Reg
                  AND NOT {ExistePagoACuenta} AND NOT {ExisteDescuento}
                ORDER BY m.Anno, TRY_CAST(m.Mes AS int), m.MovimientoId;
                """, conn, tx))
            {
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                cmd.Parameters.AddWithValue("@Puesto", puesto);
                cmd.Parameters.AddWithValue("@Reg", contratoReg);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                {
                    cuotas.Add(new CuotaPorQuitar(
                        r.GetInt32(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetInt32(2), r.IsDBNull(3) ? null : r.GetInt32(3),
                        r.GetDecimal(4), Monedas.Normalizar(r.IsDBNull(5) ? null : r.GetString(5))));
                }
            }

            // 3. Lo que impide anular: recibos vigentes, cuotas cobradas, con pagos a cuenta o con descuento.
            await using (var cmd = new SqlCommand($"""
                SELECT
                  (SELECT COUNT(*) FROM dbo.Movimiento r
                    WHERE r.EmpresaId = @EmpresaId AND r.Op = 'I' AND r.Serie IS NOT NULL
                      AND {SqlMontos.ReciboAnulado("r")} = 0
                      AND LTRIM(RTRIM(ISNULL(r.Codigo, ''))) = @Puesto AND r.Reg = @Reg),
                  (SELECT ISNULL(SUM(CASE WHEN {SqlMontos.EsDolares("r.Moneda")} = 0 THEN {SqlMontos.ReciboEnSuMoneda("r")} ELSE 0 END), 0)
                    FROM dbo.Movimiento r
                    WHERE r.EmpresaId = @EmpresaId AND r.Op = 'I' AND r.Serie IS NOT NULL
                      AND {SqlMontos.ReciboAnulado("r")} = 0
                      AND LTRIM(RTRIM(ISNULL(r.Codigo, ''))) = @Puesto AND r.Reg = @Reg),
                  (SELECT ISNULL(SUM(CASE WHEN {SqlMontos.EsDolares("r.Moneda")} = 1 THEN {SqlMontos.ReciboEnSuMoneda("r")} ELSE 0 END), 0)
                    FROM dbo.Movimiento r
                    WHERE r.EmpresaId = @EmpresaId AND r.Op = 'I' AND r.Serie IS NOT NULL
                      AND {SqlMontos.ReciboAnulado("r")} = 0
                      AND LTRIM(RTRIM(ISNULL(r.Codigo, ''))) = @Puesto AND r.Reg = @Reg),
                  (SELECT COUNT(*) FROM dbo.Movimiento m
                    WHERE m.EmpresaId = @EmpresaId AND m.Op = 'I' AND m.Serie IS NULL AND m.Mes IS NOT NULL AND m.FechaAnu IS NULL
                      AND LTRIM(RTRIM(ISNULL(m.Codigo, ''))) = @Puesto AND m.Reg = @Reg
                      AND (ISNULL(m.Estado, 0) = 1 OR NULLIF(LTRIM(RTRIM(ISNULL(m.Recibo, ''))), '') IS NOT NULL)),
                  (SELECT COUNT(*) FROM dbo.Movimiento m
                    WHERE {FiltroCuotaPendiente} AND LTRIM(RTRIM(ISNULL(m.Codigo, ''))) = @Puesto AND m.Reg = @Reg AND {ExistePagoACuenta}),
                  (SELECT COUNT(*) FROM dbo.Movimiento m
                    WHERE {FiltroCuotaPendiente} AND LTRIM(RTRIM(ISNULL(m.Codigo, ''))) = @Puesto AND m.Reg = @Reg AND {ExisteDescuento});
                """, conn, tx))
            {
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                cmd.Parameters.AddWithValue("@Puesto", puesto);
                cmd.Parameters.AddWithValue("@Reg", contratoReg);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (await r.ReadAsync(ct))
                {
                    recibos = r.GetInt32(0);
                    recibosSoles = r.GetDecimal(1);
                    recibosDolares = r.GetDecimal(2);
                    cobradas = r.GetInt32(3);
                    conPago = r.GetInt32(4);
                    conDescuento = r.GetInt32(5);
                }
            }

            // 4. Cargos sin cobrar de la cuenta corriente (mantenimiento, luz, agua): se enlazan con su cuota por tienda,
            //    concepto, mes y año, como Eliminación de Recibos Generados. Si su cuota ya está cobrada, con pagos o con
            //    descuento, el contrato no se anula; si está pendiente, se quita con el cargo.
            await using (var cmd = new SqlCommand($"""
                SELECT c.CtaCteId, q.MovimientoId, ISNULL(q.Cobrada, 0), ISNULL(q.ConPago, 0), ISNULL(q.ConDescuento, 0),
                       ISNULL(q.Grupo, ''), TRY_CAST(c.Mes AS int), c.Anno, {SqlMontos.Cuota("q")}, q.Moneda,
                       ISNULL(q.YaContada, 0)
                FROM dbo.CtaCte c{hint}
                OUTER APPLY (
                    SELECT TOP 1 m.MovimientoId, m.Grupo, m.MontoS, m.MontoD, m.Moneda,
                           CAST(CASE WHEN ISNULL(m.Estado, 0) = 1 OR NULLIF(LTRIM(RTRIM(ISNULL(m.Recibo, ''))), '') IS NOT NULL THEN 1 ELSE 0 END AS int) AS Cobrada,
                           CAST(CASE WHEN {ExistePagoACuenta} THEN 1 ELSE 0 END AS int) AS ConPago,
                           CAST(CASE WHEN {ExisteDescuento} THEN 1 ELSE 0 END AS int) AS ConDescuento,
                           -- La cuota del mismo Reg ya se contó en el paso 3 (B-60: se contaba dos veces).
                           CAST(CASE WHEN m.Reg = @Reg AND m.Mes IS NOT NULL THEN 1 ELSE 0 END AS int) AS YaContada
                    FROM dbo.Movimiento m
                    WHERE m.EmpresaId = c.EmpresaId AND m.Op = 'I' AND m.Serie IS NULL AND m.FechaAnu IS NULL
                      AND UPPER(LTRIM(RTRIM(ISNULL(c.Grupo, '')))) = 'MANTENIMIENTO'
                      AND UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))) = 'MANTENIMIENTO'
                      AND LTRIM(RTRIM(ISNULL(m.Codigo, ''))) = LTRIM(RTRIM(c.Puesto))
                      AND UPPER(LTRIM(RTRIM(ISNULL(m.Concepto, '')))) = UPPER(LTRIM(RTRIM(ISNULL(c.Concepto, ''))))
                      AND TRY_CAST(m.Mes AS int) = TRY_CAST(c.Mes AS int) AND m.Anno = c.Anno
                      AND (ISNULL(c.Reg, 0) = 0 OR m.Reg IS NULL OR m.Reg = c.Reg)
                    ORDER BY m.MovimientoId DESC
                ) q
                WHERE c.EmpresaId = @EmpresaId AND LTRIM(RTRIM(ISNULL(c.Puesto, ''))) = @Puesto AND c.Reg = @Reg
                  AND NULLIF(LTRIM(RTRIM(ISNULL(c.ReciboCan, ''))), '') IS NULL;
                """, conn, tx))
            {
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                cmd.Parameters.AddWithValue("@Puesto", puesto);
                cmd.Parameters.AddWithValue("@Reg", contratoReg);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                var yaVistas = cuotas.Select(c => c.MovimientoId).ToHashSet();
                var contadas = new HashSet<int>();
                while (await r.ReadAsync(ct))
                {
                    cargos.Add(r.GetInt32(0));
                    if (r.IsDBNull(1)) continue;
                    var cuotaId = r.GetInt32(1);
                    var impide = r.GetInt32(2) == 1 || r.GetInt32(3) == 1 || r.GetInt32(4) == 1;
                    // Una cuota impedida se cuenta una sola vez: no si ya la contó el paso 3 ni si tiene otro cargo (B-60).
                    if (impide && (r.GetInt32(10) == 1 || !contadas.Add(cuotaId))) continue;
                    if (r.GetInt32(2) == 1) cobradas++;
                    else if (r.GetInt32(3) == 1) conPago++;
                    else if (r.GetInt32(4) == 1) conDescuento++;
                    else if (yaVistas.Add(cuotaId))
                    {
                        cuotas.Add(new CuotaPorQuitar(
                            cuotaId, r.GetString(5), r.IsDBNull(6) ? null : r.GetInt32(6), r.IsDBNull(7) ? null : r.GetInt32(7),
                            r.GetDecimal(8), Monedas.Normalizar(r.IsDBNull(9) ? null : r.GetString(9))));
                    }
                }
            }
        }

        // 5. Contexto: adendas, renovaciones y el otro contrato de la tienda.
        int adendas = 0;
        int? renovadoDe = null, renovadoPor = null, regOtro = null;
        string? situacionOtro = null;
        DateTime? inicioOtro = null;
        await using (var cmd = new SqlCommand("""
            SELECT (SELECT COUNT(*) FROM dbo.ContratoAmpliacion WHERE EmpresaId = @EmpresaId AND PadronId = @PadronId),
                   (SELECT TOP 1 RegAnterior FROM dbo.ContratoRenovacion WHERE EmpresaId = @EmpresaId AND PadronNuevoId = @PadronId ORDER BY ContratoRenovacionId DESC),
                   (SELECT TOP 1 RegNuevo FROM dbo.ContratoRenovacion WHERE EmpresaId = @EmpresaId AND PadronAnteriorId = @PadronId ORDER BY ContratoRenovacionId DESC);

            SELECT TOP 1 p2.Reg, UPPER(LTRIM(RTRIM(ISNULL(p2.Situacion, '')))), p2.FechaInicio
            FROM dbo.Padron p2
            WHERE p2.EmpresaId = @EmpresaId AND LTRIM(RTRIM(ISNULL(p2.Puesto, ''))) = @Puesto AND p2.PadronId <> @PadronId
              AND ISNULL(p2.BorradoLogico, 0) = 0 AND ISNULL(p2.Activo, '') <> 'N'
              AND UPPER(LTRIM(RTRIM(ISNULL(p2.Nombre, '')))) <> 'LIBRE'
              AND UPPER(LTRIM(RTRIM(ISNULL(p2.Situacion, '')))) IN ('ACTUAL', 'FUTURO')
            ORDER BY CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(p2.Situacion, '')))) = 'ACTUAL' THEN 0 ELSE 1 END, p2.FechaInicio, p2.PadronId;
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@PadronId", padronId);
            cmd.Parameters.AddWithValue("@Puesto", puesto);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                adendas = r.GetInt32(0);
                renovadoDe = r.IsDBNull(1) ? null : r.GetInt32(1);
                renovadoPor = r.IsDBNull(2) ? null : r.GetInt32(2);
            }

            if (await r.NextResultAsync(ct) && await r.ReadAsync(ct))
            {
                regOtro = r.IsDBNull(0) ? null : r.GetInt32(0);
                situacionOtro = r.GetString(1);
                inicioOtro = r.IsDBNull(2) ? null : r.GetDateTime(2);
            }
        }

        return new ResumenAnulacionContrato
        {
            PadronId = padronId,
            Reg = reg,
            Tienda = puesto,
            Inquilino = inquilino,
            Situacion = situacion,
            FechaInicio = inicio,
            FechaFin = fin,
            PagoMensual = pago,
            Moneda = moneda,
            YaAnulado = anulado,
            Cuotas = cuotas,
            CargosCuentaCorriente = cargos,
            RecibosVigentes = recibos,
            RecibosSoles = recibosSoles,
            RecibosDolares = recibosDolares,
            CuotasCobradas = cobradas,
            CuotasConPagoACuenta = conPago,
            CuotasConDescuento = conDescuento,
            Adendas = adendas,
            RegRenovadoDe = renovadoDe,
            RegRenovadoPor = renovadoPor,
            RegOtroContrato = regOtro,
            SituacionOtroContrato = situacionOtro,
            InicioOtroContrato = inicioOtro,
        };
    }

    /// <summary>
    /// Renueva un contrato (FoxPro padron_x, RENOVAR): crea el contrato nuevo con su propio Reg,
    /// empezando donde termina el anterior, con el plazo y el pago acordados (por defecto los del
    /// anterior). El nuevo queda ACTUAL y el anterior VENCIDO: las generaciones del mes
    /// (mantenimiento, energía, deudas varias) cobran al contrato vigente, y antes le seguían
    /// cobrando al anterior porque el nuevo nacía sin situación. El anterior sigue activo para poder
    /// cobrarle lo que deba. Todo o nada, junto con el registro de la renovación.
    /// </summary>
    /// <exception cref="InvalidOperationException">El contrato ya se renovó, está de baja o no es el último de la tienda.</exception>
    /// <exception cref="ArgumentException">Plazo o pago inválidos.</exception>
    public async Task<RenovacionRealizada?> RenovarAsync(
        int empresaId, int padronId, RenovacionSolicitud solicitud, CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await EsquemaFase2.AsegurarAsync(connection, cancellationToken);

        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            // 0. Un cambio de contratos por tienda a la vez (alta, renovación y ampliación usan el mismo candado,
            //    y siempre antes de bloquear filas, para que no se esperen en orden cruzado).
            await using (var cmd = new SqlCommand(
                "SELECT LTRIM(RTRIM(Puesto)) FROM dbo.Padron WHERE PadronId = @PadronId AND EmpresaId = @EmpresaId AND BorradoLogico = 0;",
                connection, tx))
            {
                cmd.Parameters.AddWithValue("@PadronId", padronId);
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                if (await cmd.ExecuteScalarAsync(cancellationToken) is not string puestoCandado)
                {
                    return null;
                }

                await TomarCandadoAsync(connection, tx, CandadoTienda(empresaId, puestoCandado), cancellationToken);
            }

            // 1. El contrato a renovar, bloqueado para que dos renovaciones a la vez no lo dupliquen.
            string puesto, nombre;
            int? regAnterior;
            string? activo, monedaAnterior;
            DateTime? inicioAnterior, finAnterior;
            int mesesAnterior;
            decimal pagoAnterior;
            await using (var cmd = new SqlCommand("""
                SELECT LTRIM(RTRIM(Puesto)), Reg, NULLIF(LTRIM(RTRIM(Activo)), ''), LTRIM(RTRIM(ISNULL(Nombre, ''))),
                       FechaInicio, FechaFin, CAST(ISNULL(NumeroMeses, 0) AS int),
                       CAST(ISNULL(PagoMensual, 0) AS decimal(18,2)), NULLIF(LTRIM(RTRIM(Moneda)), '')
                FROM dbo.Padron WITH (UPDLOCK, ROWLOCK)
                WHERE PadronId = @PadronId AND EmpresaId = @EmpresaId AND BorradoLogico = 0;
                """, connection, tx))
            {
                cmd.Parameters.AddWithValue("@PadronId", padronId);
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
                if (!await r.ReadAsync(cancellationToken))
                {
                    return null;
                }

                puesto = r.GetString(0);
                regAnterior = r.IsDBNull(1) ? null : r.GetInt32(1);
                activo = r.IsDBNull(2) ? null : r.GetString(2);
                nombre = r.GetString(3);
                inicioAnterior = r.IsDBNull(4) ? null : r.GetDateTime(4);
                finAnterior = r.IsDBNull(5) ? null : r.GetDateTime(5);
                mesesAnterior = r.GetInt32(6);
                pagoAnterior = r.GetDecimal(7);
                monedaAnterior = r.IsDBNull(8) ? null : r.GetString(8);
            }

            if (string.Equals(activo, "N", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("El contrato está dado de baja: no se puede renovar.");
            }

            if (string.Equals(nombre, "LIBRE", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("La tienda está libre: registre un contrato nuevo en lugar de renovar.");
            }

            // Por omisión empieza el primer día libre del anterior: con fin «último día» (31/12) es el 01/01, no el
            // 31/12, que ya tiene cuota.
            var inicioSiguiente = ContratoSiguiente.FinExclusivo(inicioAnterior, mesesAnterior, finAnterior);
            var inicio = (solicitud.FechaInicio ?? inicioSiguiente ?? HoraPeru.Hoy()).Date;
            var meses = solicitud.NumeroMeses ?? mesesAnterior;
            var pago = solicitud.PagoMensual ?? pagoAnterior;
            var moneda = string.IsNullOrWhiteSpace(solicitud.Moneda) ? monedaAnterior : solicitud.Moneda.Trim();
            if (meses is < 1 or > 120)
            {
                throw new ArgumentException("Indique el plazo de la renovación: entre 1 y 120 meses.");
            }

            if (pago <= 0m || pago > 999_999.99m)
            {
                throw new ArgumentException("Indique el pago mensual de la renovación.");
            }

            var fin = inicio.AddMonths(meses);

            // El contrato nuevo empieza cuando termina el que se renueva, nunca antes: esos meses ya tienen
            // cuota en el anterior y se cobrarían dos veces.
            var superposicion = ContratoSiguiente.MotivoSuperposicion(puesto, finAnterior, inicioSiguiente, inicio);
            if (superposicion is not null)
            {
                throw new ContratoEnConflictoException(superposicion);
            }

            // Si empieza después de hoy queda FUTURO y el anterior sigue ACTUAL hasta entonces (lo cambia
            // ContratosFuturosHostedService ese día); si empieza hoy o antes, el anterior queda VENCIDO ya.
            var (situacionNueva, cierraAnterior) = ContratoSiguiente.EstadoAlCrear(inicio, HoraPeru.Hoy());

            // 2. Una renovación por contrato: renovarlo otra vez dejaría dos contratos para el mismo período.
            await using (var cmd = new SqlCommand("""
                SELECT TOP 1 cr.RegNuevo
                FROM dbo.ContratoRenovacion cr
                JOIN dbo.Padron p ON p.PadronId = cr.PadronNuevoId AND p.BorradoLogico = 0
                WHERE cr.EmpresaId = @EmpresaId AND cr.PadronAnteriorId = @PadronId
                ORDER BY cr.ContratoRenovacionId DESC;
                """, connection, tx))
            {
                cmd.Parameters.AddWithValue("@PadronId", padronId);
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                var regNuevo = await cmd.ExecuteScalarAsync(cancellationToken);
                if (regNuevo is not null && regNuevo is not DBNull)
                {
                    throw new ContratoEnConflictoException($"Este contrato ya se renovó: el contrato nuevo es el Reg {regNuevo}.");
                }
            }

            // 3. Solo se renueva el último contrato de la tienda.
            await using (var cmd = new SqlCommand("""
                SELECT TOP 1 Reg, FechaInicio
                FROM dbo.Padron
                WHERE EmpresaId = @EmpresaId
                  AND BorradoLogico = 0
                  AND ISNULL(Activo, '') <> 'N'
                  AND LTRIM(RTRIM(Puesto)) = @Puesto
                  AND PadronId <> @PadronId
                  AND UPPER(LTRIM(RTRIM(ISNULL(Nombre, '')))) <> 'LIBRE'
                  AND FechaInicio > @InicioAnterior
                ORDER BY FechaInicio DESC;
                """, connection, tx))
            {
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                cmd.Parameters.AddWithValue("@PadronId", padronId);
                cmd.Parameters.AddWithValue("@Puesto", puesto);
                cmd.Parameters.AddWithValue("@InicioAnterior", (object?)inicioAnterior ?? DateTime.MinValue.AddYears(1800));
                await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
                if (await r.ReadAsync(cancellationToken))
                {
                    var reg = r.IsDBNull(0) ? "sin Reg" : r.GetInt32(0).ToString();
                    var desde = r.IsDBNull(1) ? string.Empty : $" que empieza el {r.GetDateTime(1):dd/MM/yyyy}";
                    throw new ContratoEnConflictoException(
                        $"La tienda {puesto} ya tiene un contrato más reciente{desde} (Reg {reg}): renueve ese contrato.");
                }
            }

            // 4. El contrato nuevo: copia del anterior con su propio Reg, ACTUAL (o FUTURO) y con el plazo acordado.
            const string insertSql = """
                -- NEXT VALUE FOR no se puede usar dentro de una subconsulta (restriccion de
                -- SQL Server): con el SELECT envolvente la renovacion fallaba con error 500.
                DECLARE @NewReg int = NEXT VALUE FOR dbo.PadronRegSeq;

                INSERT INTO dbo.Padron (
                    Puesto, PisoId, Nombre, DNI, RUC, Direccion, Telefono, Celular, Email, Observaciones,
                    MontoAlquiler, Metraje, FechaInicio, FechaFin, NumeroCarnet, Situacion, Estado, EmpresaId,
                    FechaCreacion, FechaModificacion, Reg, NumeroPartida, RepresentanteLegal, Fax, Orden,
                    OrdenPuesto, MontoTotal, MontoBase, MontoArbitrios, PagoMensual, Arbitrio, Varios,
                    Diferencia, NumeroMeses, FechaInicioMes, Mes, Anno, Luz, LecturaAnterior, LecturaActual,
                    Consumo, MarcaLuz, ReciboLuz, LecturaAnterior1, LecturaActual1, ConsumoAgua, CargoFijo,
                    Redondeo, TotalFactura, CancelaAlquiler, CancelaMantenimiento, Marca, Activo, Moneda,
                    Libre, Upe, Observaciones1, PisoTexto, TiendaId, InquilinoId, EstadoContrato,
                    LecturaManual
                )
                SELECT
                    p.Puesto, p.PisoId, p.Nombre, p.DNI, p.RUC, p.Direccion, p.Telefono, p.Celular, p.Email, '',
                    0, p.Metraje, @Inicio, @Fin, p.NumeroCarnet, @SituacionNueva, p.Estado, p.EmpresaId,
                    SYSDATETIME(), NULL, @NewReg, p.NumeroPartida, p.RepresentanteLegal, p.Fax, p.Orden,
                    p.OrdenPuesto, p.MontoTotal, p.MontoBase, p.MontoArbitrios, @Pago, 0, 0,
                    -- El medidor sigue siendo el de la tienda: las lecturas de luz y agua pasan al
                    -- contrato nuevo. Si se reiniciaban en cero, el mes siguiente se cobraba todo
                    -- el consumo acumulado desde que se instaló el medidor.
                    0, @Meses, p.FechaInicioMes, '', 0, 0, p.LecturaAnterior, p.LecturaActual,
                    0, '', '', p.LecturaAnterior1, p.LecturaActual1, 0, 0,
                    p.Redondeo, p.TotalFactura, 'PENDIENTE', 'PENDIENTE', '', 'S', @Moneda,
                    '', p.Upe, '', p.PisoTexto, p.TiendaId, p.InquilinoId, 'ACTIVO',
                    p.LecturaManual
                FROM dbo.Padron p
                WHERE p.PadronId = @PadronId AND p.EmpresaId = @EmpresaId;

                DECLARE @NewId int = CAST(SCOPE_IDENTITY() AS int);

                -- El anterior termina: queda VENCIDO pero activo, para cobrarle lo que deba. Si el nuevo es
                -- a futuro, el anterior sigue ACTUAL hasta que el nuevo empiece.
                IF @CierraAnterior = 1
                    UPDATE dbo.Padron
                    SET Situacion = 'VENCIDO',
                        EstadoContrato = 'VENCIDO',
                        FechaModificacion = SYSDATETIME()
                    WHERE PadronId = @PadronId AND EmpresaId = @EmpresaId;

                INSERT INTO dbo.ContratoRenovacion
                    (EmpresaId, PadronAnteriorId, RegAnterior, PadronNuevoId, RegNuevo, Tienda,
                     FechaInicio, FechaFin, NumeroMeses, PagoMensual, Moneda, Usuario)
                VALUES
                    (@EmpresaId, @PadronId, @RegAnterior, @NewId, @NewReg, @Puesto,
                     @Inicio, @Fin, @Meses, @Pago, @Moneda, @Usuario);

                SELECT PadronId, Puesto, Reg, PisoTexto, PagoMensual, Moneda,
                       FechaInicio, FechaFin, NumeroMeses
                FROM dbo.Padron
                WHERE PadronId = @NewId;
                """;

            RenovacionContrato nuevo;
            await using (var cmd = new SqlCommand(insertSql, connection, tx))
            {
                cmd.Parameters.AddWithValue("@PadronId", padronId);
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                cmd.Parameters.AddWithValue("@Puesto", puesto);
                cmd.Parameters.AddWithValue("@RegAnterior", (object?)regAnterior ?? DBNull.Value);
                cmd.Parameters.Add("@Inicio", System.Data.SqlDbType.DateTime2).Value = inicio;
                cmd.Parameters.Add("@Fin", System.Data.SqlDbType.DateTime2).Value = fin;
                cmd.Parameters.AddWithValue("@Meses", meses);
                cmd.Parameters.AddWithValue("@Pago", pago);
                cmd.Parameters.AddWithValue("@Moneda", (object?)moneda ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Usuario", (object?)solicitud.Usuario ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@SituacionNueva", situacionNueva);
                cmd.Parameters.AddWithValue("@CierraAnterior", cierraAnterior);

                await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
                if (!await r.ReadAsync(cancellationToken))
                {
                    throw new InvalidOperationException("No se pudo crear el contrato renovado.");
                }

                nuevo = new RenovacionContrato(
                    PadronId:     r.GetInt32(0),
                    Puesto:       r.IsDBNull(1) ? string.Empty : r.GetString(1).Trim(),
                    Reg:          r.IsDBNull(2) ? null : r.GetInt32(2),
                    Piso:         r.IsDBNull(3) ? null : r.GetString(3).Trim(),
                    PagoMensual:  r.IsDBNull(4) ? 0m : r.GetDecimal(4),
                    Moneda:       r.IsDBNull(5) ? "SOLES" : r.GetString(5).Trim(),
                    FechaInicio:  r.IsDBNull(6) ? inicio : r.GetDateTime(6),
                    FechaFin:     r.IsDBNull(7) ? fin : r.GetDateTime(7),
                    NumeroMeses:  r.IsDBNull(8) ? meses : (int)r.GetDecimal(8));
            }

            await tx.CommitAsync(cancellationToken);
            return new RenovacionRealizada(nuevo, padronId, regAnterior, situacionNueva, cierraAnterior);
        }
        catch
        {
            if (tx.Connection is not null)
            {
                await tx.RollbackAsync(cancellationToken);
            }
            throw;
        }
    }

    /// <summary>
    /// Amplía el plazo del mismo contrato con una adenda (no crea otro Reg): suma meses desde su última cuota, deja el pago
    /// mensual acordado para ellos, actualiza la fila heredada de SituacionActual y registra la adenda numerada.
    /// Las cuotas de los meses nuevos las genera el servicio con el período que devuelve.
    /// </summary>
    /// <exception cref="InvalidOperationException">Contrato de baja, libre, vencido o que se cruzaría con el siguiente.</exception>
    /// <exception cref="ArgumentException">Meses o pago inválidos, o sin fecha de fin.</exception>
    public async Task<AmpliacionRealizada?> AmpliarAsync(
        int empresaId, int padronId, AmpliacionSolicitud solicitud, CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await EsquemaFase2.AsegurarAsync(connection, cancellationToken);

        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            await using (var cmd = new SqlCommand(
                "SELECT LTRIM(RTRIM(Puesto)) FROM dbo.Padron WHERE PadronId = @PadronId AND EmpresaId = @EmpresaId AND BorradoLogico = 0;",
                connection, tx))
            {
                cmd.Parameters.AddWithValue("@PadronId", padronId);
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                if (await cmd.ExecuteScalarAsync(cancellationToken) is not string puestoCandado)
                {
                    return null;
                }

                await TomarCandadoAsync(connection, tx, CandadoTienda(empresaId, puestoCandado), cancellationToken);
            }

            string puesto, nombre, situacion;
            int? reg;
            string? activo, moneda, piso;
            DateTime? inicio, fin;
            int meses;
            decimal pagoActual;
            await using (var cmd = new SqlCommand("""
                SELECT LTRIM(RTRIM(Puesto)), Reg, NULLIF(LTRIM(RTRIM(Activo)), ''), LTRIM(RTRIM(ISNULL(Nombre, ''))),
                       UPPER(LTRIM(RTRIM(ISNULL(Situacion, '')))), FechaFin, CAST(ISNULL(NumeroMeses, 0) AS int),
                       CAST(ISNULL(PagoMensual, 0) AS decimal(18,2)), NULLIF(LTRIM(RTRIM(Moneda)), ''), PisoTexto, FechaInicio
                FROM dbo.Padron WITH (UPDLOCK, ROWLOCK)
                WHERE PadronId = @PadronId AND EmpresaId = @EmpresaId AND BorradoLogico = 0;
                """, connection, tx))
            {
                cmd.Parameters.AddWithValue("@PadronId", padronId);
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
                if (!await r.ReadAsync(cancellationToken))
                {
                    return null;
                }

                puesto = r.GetString(0);
                reg = r.IsDBNull(1) ? null : r.GetInt32(1);
                activo = r.IsDBNull(2) ? null : r.GetString(2);
                nombre = r.GetString(3);
                situacion = r.GetString(4);
                fin = r.IsDBNull(5) ? null : r.GetDateTime(5);
                meses = r.GetInt32(6);
                pagoActual = r.GetDecimal(7);
                moneda = r.IsDBNull(8) ? null : r.GetString(8);
                piso = r.IsDBNull(9) ? null : r.GetString(9).Trim();
                inicio = r.IsDBNull(10) ? null : r.GetDateTime(10);
            }

            if (string.Equals(activo, "N", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("El contrato está dado de baja: no se puede ampliar.");
            }

            if (string.Equals(nombre, "LIBRE", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("La tienda está libre: registre un contrato nuevo.");
            }

            if (situacion is not ("ACTUAL" or ContratoSiguiente.Futuro))
            {
                throw new InvalidOperationException(
                    $"Solo se amplía un contrato vigente o a futuro, y este está {(situacion.Length > 0 ? situacion : "sin situación")}.");
            }

            // Las cuotas nuevas empiezan el mes siguiente a la última del contrato (con fin «último día», 31/12, es el
            // 01/01): antes empezaban en el fin, la primera caía en un mes ya cobrado y se perdía la última (B-27).
            var plazo = ContratoSiguiente.Ampliar(inicio, fin, meses, solicitud.MesesAgregados);
            var (finAnterior, finNuevo, mesesTotal) = (plazo.FinAnterior, plazo.FinNuevo, plazo.MesesTotal);
            var finCuotas = plazo.InicioCuotas.AddMonths(solicitud.MesesAgregados);
            var pago = solicitud.PagoMensual ?? pagoActual;
            if (pago <= 0m || pago > 999_999.99m)
            {
                throw new ArgumentException("Indique el pago mensual de los meses que se agregan.");
            }

            // Un doble envío (doble clic, reintento) no deja dos adendas: la misma ampliación repetida en unos segundos se
            // rechaza (B-33). Para sumar más meses de verdad basta con esperar.
            await using (var cmd = new SqlCommand("""
                SELECT TOP 1 Numero, DATEDIFF(second, FechaRegistro, SYSUTCDATETIME())
                FROM dbo.ContratoAmpliacion
                WHERE EmpresaId = @EmpresaId AND PadronId = @PadronId AND MesesAgregados = @Meses
                  AND FechaRegistro >= DATEADD(second, -@Ventana, SYSUTCDATETIME())
                ORDER BY ContratoAmpliacionId DESC;
                """, connection, tx))
            {
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                cmd.Parameters.AddWithValue("@PadronId", padronId);
                cmd.Parameters.AddWithValue("@Meses", solicitud.MesesAgregados);
                cmd.Parameters.AddWithValue("@Ventana", SegundosDobleEnvio);
                await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
                if (await r.ReadAsync(cancellationToken))
                {
                    throw new ContratoEnConflictoException(
                        $"La adenda Nº {r.GetInt32(0)} de este contrato, por {solicitud.MesesAgregados} mes(es), se registró hace " +
                        $"{Math.Max(0, r.GetInt32(1))} segundo(s): no se repite por si fue un doble envío. Si de verdad hay que " +
                        "sumar otros meses, vuelva a intentarlo en unos segundos.");
                }
            }

            // La ampliación no puede cruzarse con un contrato siguiente de la misma tienda (a futuro o ya renovado): uno
            // que empieza después que este y antes de que terminen las cuotas nuevas. Solo cuentan los que siguen en pie
            // (ACTUAL o FUTURO): uno posterior ya VENCIDO o sin situación trababa la adenda sin motivo (B-40).
            await using (var cmd = new SqlCommand("""
                SELECT TOP 1 Reg, FechaInicio
                FROM dbo.Padron
                WHERE EmpresaId = @EmpresaId
                  AND BorradoLogico = 0
                  AND ISNULL(Activo, '') <> 'N'
                  AND LTRIM(RTRIM(Puesto)) = @Puesto
                  AND PadronId <> @PadronId
                  AND UPPER(LTRIM(RTRIM(ISNULL(Nombre, '')))) <> 'LIBRE'
                  AND UPPER(LTRIM(RTRIM(ISNULL(Situacion, '')))) IN ('ACTUAL', 'FUTURO')
                  AND FechaInicio > ISNULL(@InicioEste, DATEADD(day, -1, @FinAnterior))
                  AND FechaInicio < @FinCuotas
                ORDER BY FechaInicio;
                """, connection, tx))
            {
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                cmd.Parameters.AddWithValue("@Puesto", puesto);
                cmd.Parameters.AddWithValue("@PadronId", padronId);
                cmd.Parameters.Add("@InicioEste", System.Data.SqlDbType.DateTime2).Value = (object?)inicio ?? DBNull.Value;
                cmd.Parameters.Add("@FinAnterior", System.Data.SqlDbType.DateTime2).Value = finAnterior;
                cmd.Parameters.Add("@FinCuotas", System.Data.SqlDbType.DateTime2).Value = finCuotas;
                await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
                if (await r.ReadAsync(cancellationToken))
                {
                    var regSiguiente = r.IsDBNull(0) ? "sin Reg" : r.GetInt32(0).ToString();
                    var desde = r.IsDBNull(1) ? string.Empty : $" que empieza el {r.GetDateTime(1):dd/MM/yyyy}";
                    throw new ContratoEnConflictoException(
                        $"La tienda {puesto} ya tiene un contrato siguiente{desde} (Reg {regSiguiente}): la ampliación hasta el " +
                        $"{finNuevo:dd/MM/yyyy} se cruzaría con él.");
                }
            }

            const string ampliarSql = """
                UPDATE dbo.Padron
                SET FechaFin = @FinNuevo,
                    NumeroMeses = @MesesTotal,
                    PagoMensual = @Pago,
                    CancelaAlquiler = 'PENDIENTE',
                    FechaModificacion = SYSDATETIME()
                WHERE PadronId = @PadronId AND EmpresaId = @EmpresaId;

                -- La fila heredada de SituacionActual: sin sumar la ampliación, al pagar el total original el
                -- contrato se marcaba CANCELADO aunque quedaran las cuotas nuevas.
                UPDATE dbo.SituacionActual
                SET Meses = ISNULL(Meses, 0) + @Meses,
                    FechaFin = @FinNuevo,
                    Mensual = @Pago,
                    TotalDolares = ISNULL(TotalDolares, 0) + CASE WHEN @EsDolares = 1 THEN @Total ELSE 0 END,
                    SaldoDolares = ISNULL(SaldoDolares, 0) + CASE WHEN @EsDolares = 1 THEN @Total ELSE 0 END,
                    TotalSoles   = ISNULL(TotalSoles, 0)   + CASE WHEN @EsDolares = 0 THEN @Total ELSE 0 END,
                    SaldoSoles   = ISNULL(SaldoSoles, 0)   + CASE WHEN @EsDolares = 0 THEN @Total ELSE 0 END
                WHERE EmpresaId = @EmpresaId AND LTRIM(RTRIM(Tienda)) = @Puesto AND Reg = @Reg;

                INSERT INTO dbo.ContratoAmpliacion
                    (EmpresaId, PadronId, Reg, Tienda, Numero, FechaFinAnterior, FechaFinNueva, MesesAnteriores,
                     MesesAgregados, PagoMensual, Moneda, Observacion, Usuario)
                OUTPUT INSERTED.ContratoAmpliacionId, INSERTED.Numero
                SELECT @EmpresaId, @PadronId, @Reg, @Puesto,
                       ISNULL((SELECT MAX(Numero) FROM dbo.ContratoAmpliacion WHERE EmpresaId = @EmpresaId AND PadronId = @PadronId), 0) + 1,
                       @FinAnterior, @FinNuevo, @MesesAnteriores, @Meses, @Pago, @Moneda, @Observacion, @Usuario;
                """;

            int ampliacionId, numero;
            await using (var cmd = new SqlCommand(ampliarSql, connection, tx))
            {
                cmd.Parameters.AddWithValue("@PadronId", padronId);
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                cmd.Parameters.AddWithValue("@Puesto", puesto);
                cmd.Parameters.AddWithValue("@Reg", (object?)reg ?? DBNull.Value);
                cmd.Parameters.Add("@FinAnterior", System.Data.SqlDbType.DateTime2).Value = finAnterior;
                cmd.Parameters.Add("@FinNuevo", System.Data.SqlDbType.DateTime2).Value = finNuevo;
                cmd.Parameters.AddWithValue("@MesesTotal", mesesTotal);
                cmd.Parameters.AddWithValue("@MesesAnteriores", meses);
                cmd.Parameters.AddWithValue("@Meses", solicitud.MesesAgregados);
                cmd.Parameters.AddWithValue("@Pago", pago);
                cmd.Parameters.AddWithValue("@Total", pago * solicitud.MesesAgregados);
                cmd.Parameters.AddWithValue("@EsDolares", Monedas.EsDolares(moneda));
                cmd.Parameters.AddWithValue("@Moneda", (object?)moneda ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Observacion", string.IsNullOrWhiteSpace(solicitud.Observacion)
                    ? DBNull.Value : solicitud.Observacion.Trim()[..Math.Min(400, solicitud.Observacion.Trim().Length)]);
                cmd.Parameters.AddWithValue("@Usuario", (object?)solicitud.Usuario ?? DBNull.Value);

                await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
                if (!await r.ReadAsync(cancellationToken))
                {
                    throw new InvalidOperationException("No se pudo registrar la ampliación del contrato.");
                }

                ampliacionId = r.GetInt32(0);
                numero = r.GetInt32(1);
            }

            await tx.CommitAsync(cancellationToken);

            var periodo = new RenovacionContrato(
                PadronId: padronId, Puesto: puesto, Reg: reg, Piso: piso, PagoMensual: pago,
                Moneda: moneda ?? "SOLES", FechaInicio: plazo.InicioCuotas, FechaFin: finNuevo, NumeroMeses: solicitud.MesesAgregados);
            return new AmpliacionRealizada(ampliacionId, numero, periodo, finAnterior, finNuevo, mesesTotal);
        }
        catch
        {
            if (tx.Connection is not null)
            {
                await tx.RollbackAsync(cancellationToken);
            }
            throw;
        }
    }

    public async Task<IReadOnlyList<AmpliacionContrato>> ListarAmpliacionesAsync(
        int empresaId, int padronId, int? ampliacionId = null, CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await EsquemaFase2.AsegurarAsync(connection, cancellationToken);

        await using var cmd = new SqlCommand("""
            SELECT ContratoAmpliacionId, PadronId, Reg, Tienda, Numero, FechaFinAnterior, FechaFinNueva, MesesAnteriores,
                   MesesAgregados, PagoMensual, Moneda, Observacion, Usuario, FechaRegistro
            FROM dbo.ContratoAmpliacion
            WHERE EmpresaId = @EmpresaId AND PadronId = @PadronId
              AND (@AmpliacionId IS NULL OR ContratoAmpliacionId = @AmpliacionId)
            ORDER BY Numero;
            """, connection);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@PadronId", padronId);
        cmd.Parameters.AddWithValue("@AmpliacionId", (object?)ampliacionId ?? DBNull.Value);

        var lista = new List<AmpliacionContrato>();
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await r.ReadAsync(cancellationToken))
        {
            lista.Add(new AmpliacionContrato(
                r.GetInt32(0), r.GetInt32(1), r.IsDBNull(2) ? null : r.GetInt32(2), r.GetString(3).Trim(), r.GetInt32(4),
                r.GetDateTime(5), r.GetDateTime(6), r.GetInt32(7), r.GetInt32(8), r.GetDecimal(9),
                r.IsDBNull(10) ? null : r.GetString(10), r.IsDBNull(11) ? null : r.GetString(11),
                r.IsDBNull(12) ? null : r.GetString(12), r.GetDateTime(13)));
        }

        return lista;
    }

    /// <summary>
    /// Pasa a ACTUAL los contratos a futuro cuyo inicio ya llegó (fecha de Lima) y deja VENCIDO al que reemplazan
    /// en la misma tienda. Lo corre ContratosFuturosHostedService al arrancar y cada hora, en todas las galerías.
    /// Si en una tienda empezaron varios a la vez (la API estuvo apagada), manda el que empezó último: los
    /// anteriores ya terminaron y quedan VENCIDO, para que nunca haya dos ACTUAL.
    /// <para>Va tienda por tienda y con el candado de la tienda (el mismo del alta, la renovación y la ampliación):
    /// antes bloqueaba todo el padrón y podía trabar a quien estaba guardando un contrato (B-31). Una tienda con el
    /// candado tomado se activa en la vuelta siguiente.</para>
    /// <para>Los contratos sin puesto no son de ninguna tienda y no se activan (antes se tomaban todos juntos como una
    /// tienda, sin candado). Si una tienda falla por otro motivo, queda en el log y se sigue con las demás (B-38).</para>
    /// </summary>
    public async Task<int> ActivarContratosFuturosAsync(CancellationToken cancellationToken = default)
    {
        var tiendas = new List<(int EmpresaId, string Puesto)>();
        await using (var connection = CreateConnection())
        {
            await connection.OpenAsync(cancellationToken);
            await using var cmd = new SqlCommand($"""
                SELECT DISTINCT EmpresaId, LTRIM(RTRIM(Puesto))
                FROM dbo.Padron
                WHERE BorradoLogico = 0
                  AND ISNULL(Activo, '') <> 'N'
                  AND LTRIM(RTRIM(ISNULL(Puesto, ''))) <> ''
                  AND UPPER(LTRIM(RTRIM(ISNULL(Situacion, '')))) = 'FUTURO'
                  AND FechaInicio IS NOT NULL
                  AND CAST(FechaInicio AS date) <= {HoraPeru.SqlHoy};
                """, connection) { CommandTimeout = 60 };
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                tiendas.Add((r.GetInt32(0), r.GetString(1)));
            }
        }

        var activados = 0;
        foreach (var (empresaId, puesto) in tiendas)
        {
            await using var connection = CreateConnection();
            await connection.OpenAsync(cancellationToken);
            await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
            try
            {
                await TomarCandadoAsync(connection, tx, CandadoTienda(empresaId, puesto), cancellationToken);

                await using (var cmd = new SqlCommand(SqlActivarFuturoDeTienda, connection, tx) { CommandTimeout = 60 })
                {
                    cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                    cmd.Parameters.AddWithValue("@Puesto", puesto);
                    activados += Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken));
                }

                await tx.CommitAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                if (tx.Connection is not null)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                }

                // Alguien está guardando un contrato de esa tienda: se activa en la vuelta siguiente. Cualquier otro error
                // queda en el log y no deja sin activar a las tiendas que faltan.
                if (ex is not ContratoEnConflictoException)
                {
                    _logger.LogWarning(ex,
                        "[ContratosFuturos] No se pudo activar el contrato a futuro de la tienda {Puesto} (galería {EmpresaId}); se reintenta en la vuelta siguiente.",
                        puesto, empresaId);
                }
            }
        }

        return activados;
    }

    /// <summary>
    /// Activa en una tienda el contrato a futuro que empezó último y deja VENCIDO lo que reemplaza (el vigente y los a
    /// futuro que empezaron antes). Devuelve cuántos pasaron a ACTUAL (0 o 1).
    /// </summary>
    private static readonly string SqlActivarFuturoDeTienda = $"""
        SET NOCOUNT ON;
        DECLARE @Hoy date = {HoraPeru.SqlHoy};
        DECLARE @Entra int, @Inicio date, @Activados int = 0;

        SELECT TOP 1 @Entra = PadronId, @Inicio = CAST(FechaInicio AS date)
        FROM dbo.Padron WITH (UPDLOCK, ROWLOCK)
        WHERE EmpresaId = @EmpresaId
          AND LTRIM(RTRIM(ISNULL(Puesto, ''))) = @Puesto
          AND BorradoLogico = 0
          AND ISNULL(Activo, '') <> 'N'
          AND UPPER(LTRIM(RTRIM(ISNULL(Situacion, '')))) = 'FUTURO'
          AND FechaInicio IS NOT NULL
          AND CAST(FechaInicio AS date) <= @Hoy
        ORDER BY FechaInicio DESC, PadronId DESC;

        IF @Entra IS NOT NULL
        BEGIN
            -- Lo que el contrato que entra reemplaza: el vigente y los a futuro que empezaron antes que él.
            UPDATE dbo.Padron
            SET Situacion = 'VENCIDO',
                EstadoContrato = 'VENCIDO',
                FechaModificacion = SYSDATETIME()
            WHERE EmpresaId = @EmpresaId
              AND LTRIM(RTRIM(ISNULL(Puesto, ''))) = @Puesto
              AND BorradoLogico = 0
              AND PadronId <> @Entra
              AND UPPER(LTRIM(RTRIM(ISNULL(Situacion, '')))) IN ('ACTUAL', 'FUTURO')
              AND (FechaInicio IS NULL OR CAST(FechaInicio AS date) < @Inicio
                   OR (CAST(FechaInicio AS date) = @Inicio AND PadronId < @Entra));

            UPDATE dbo.Padron
            SET Situacion = 'ACTUAL',
                EstadoContrato = 'ACTIVO',
                FechaModificacion = SYSDATETIME()
            WHERE PadronId = @Entra;

            SET @Activados = @@ROWCOUNT;
        END

        SELECT @Activados;
        """;

    /// <summary>
    /// El contrato vigente o a futuro de la tienda que termina último (el que el contrato siguiente tiene que seguir),
    /// con el nombre del inquilino y su primer día libre; null si la tienda no tiene ninguno.
    /// </summary>
    public async Task<ContratoVigenteDeTienda?> ObtenerVigenteDeTiendaAsync(
        int empresaId, string puesto, CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var cmd = new SqlCommand($"""
            SELECT TOP 1 p.PadronId, p.Reg,
                   COALESCE(NULLIF(LTRIM(RTRIM(i.Nombre)), ''), LTRIM(RTRIM(ISNULL(p.Nombre, '')))),
                   UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))), p.FechaInicio, p.FechaFin, x.InicioSiguiente
            FROM dbo.Padron p
            LEFT JOIN dbo.Inquilino i ON i.InquilinoId = p.InquilinoId
            CROSS APPLY (SELECT {FinExclusivoSql("p")} AS InicioSiguiente) x
            WHERE p.EmpresaId = @EmpresaId
              AND p.BorradoLogico = 0
              AND ISNULL(p.Activo, '') <> 'N'
              AND LTRIM(RTRIM(p.Puesto)) = @Puesto
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Nombre, '')))) <> 'LIBRE'
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) IN ('ACTUAL', 'FUTURO')
            ORDER BY CASE WHEN x.InicioSiguiente IS NULL THEN 0 ELSE 1 END, x.InicioSiguiente DESC, p.PadronId DESC;
            """, connection);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Puesto", puesto.Trim());
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await r.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new ContratoVigenteDeTienda(
            r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.GetString(2), r.GetString(3),
            r.IsDBNull(4) ? null : r.GetDateTime(4), r.IsDBNull(5) ? null : r.GetDateTime(5),
            r.IsDBNull(6) ? null : r.GetDateTime(6));
    }

    public async Task<RenovacionContrato?> ObtenerContratoAsync(int empresaId, int padronId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT PadronId, Puesto, Reg, PisoTexto, PagoMensual, Moneda,
                   FechaInicio, FechaFin, NumeroMeses
            FROM dbo.Padron
            WHERE PadronId = @PadronId AND EmpresaId = @EmpresaId;
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@PadronId", padronId);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new RenovacionContrato(
            PadronId:     reader.GetInt32(0),
            Puesto:       reader.IsDBNull(1) ? string.Empty : reader.GetString(1).Trim(),
            Reg:          reader.IsDBNull(2) ? null : reader.GetInt32(2),
            Piso:         reader.IsDBNull(3) ? null : reader.GetString(3).Trim(),
            PagoMensual:  reader.IsDBNull(4) ? 0m : reader.GetDecimal(4),
            Moneda:       reader.IsDBNull(5) ? "SOLES" : reader.GetString(5).Trim(),
            FechaInicio:  reader.IsDBNull(6) ? DateTime.Today : reader.GetDateTime(6),
            FechaFin:     reader.IsDBNull(7) ? DateTime.Today : reader.GetDateTime(7),
            NumeroMeses:  reader.IsDBNull(8) ? 0 : (int)reader.GetDecimal(8));
    }

    public async Task<IReadOnlyList<(int PadronId, string Puesto, string Nombre, string Situacion, string PisoNombre, int PisoOrden)>> ListarParaGestionAsync(int empresaId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                p.PadronId,
                p.Puesto,
                ISNULL(ISNULL(i.Nombre, p.Nombre), '') AS Nombre,
                ISNULL(p.Situacion, '') AS Situacion,
                CASE WHEN p.PisoId IS NOT NULL
                     THEN COALESCE(NULLIF(piso.Nombre, ''), CAST(piso.Numero AS NVARCHAR(50)))
                     ELSE '' END AS PisoNombre,
                COALESCE(piso.Numero, 0) AS PisoOrden
            FROM dbo.PadronActivo p WITH (NOLOCK)
            LEFT JOIN dbo.Piso piso WITH (NOLOCK) ON piso.PisoId = p.PisoId
            LEFT JOIN dbo.Inquilino i WITH (NOLOCK) ON i.InquilinoId = p.InquilinoId
            WHERE p.EmpresaId = @EmpresaId
              -- Los firmados a futuro también: desde aquí se pueden dejar sin efecto (VENCIDO o LIBRE).
              AND p.Situacion IN ('ACTUAL', 'FUTURO', 'LIBRE')
            ORDER BY PisoOrden, p.Puesto;
            """;

        var items = new List<(int, string, string, string, string, int)>();

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add((
                reader.GetInt32(reader.GetOrdinal("PadronId")),
                reader.GetString(reader.GetOrdinal("Puesto")),
                reader.GetString(reader.GetOrdinal("Nombre")),
                reader.GetString(reader.GetOrdinal("Situacion")),
                reader.GetString(reader.GetOrdinal("PisoNombre")),
                reader.GetInt32(reader.GetOrdinal("PisoOrden"))
            ));
        }

        return items;
    }

    public async Task<bool> ActualizarSituacionAsync(int empresaId, int padronId, string situacion, CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE dbo.Padron
            SET Situacion = @Situacion,
                EstadoContrato = CASE WHEN @Situacion IN ('ACTUAL', 'FUTURO') THEN 'ACTIVO'
                                      WHEN @Situacion = 'VENCIDO' THEN 'VENCIDO'
                                      ELSE 'LIBRE' END,
                FechaModificacion = GETDATE()
            WHERE PadronId = @PadronId AND EmpresaId = @EmpresaId;
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            var pedida = situacion.Trim().ToUpperInvariant();
            var queda = pedida;
            if (pedida is "ACTUAL" or ContratoSiguiente.Futuro)
            {
                // El candado de la tienda va antes de bloquear filas, como en el alta y la renovación.
                await using (var cmd = new SqlCommand(
                    "SELECT LTRIM(RTRIM(Puesto)) FROM dbo.Padron WHERE PadronId = @PadronId AND EmpresaId = @EmpresaId AND BorradoLogico = 0;",
                    connection, tx))
                {
                    cmd.Parameters.AddWithValue("@PadronId", padronId);
                    cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                    if (await cmd.ExecuteScalarAsync(cancellationToken) is not string puestoCandado)
                    {
                        return false;
                    }

                    if (puestoCandado.Length > 0)
                    {
                        await TomarCandadoAsync(connection, tx, CandadoTienda(empresaId, puestoCandado), cancellationToken);
                    }
                }

                var guardado = await LeerContratoAsync(connection, tx, empresaId, padronId, cancellationToken);
                if (guardado is null)
                {
                    return false;
                }

                if (CuidaVigencia(guardado.Puesto, guardado.Nombre, guardado.Activo, pedida))
                {
                    queda = await SituacionQueQuedaAsync(
                        connection, tx, empresaId, padronId, guardado, guardado.Puesto, pedida,
                        guardado.FechaInicio, guardado.FechaFin, guardado.NumeroMeses, cancellationToken);
                }
            }

            await using var command = new SqlCommand(sql, connection, tx);
            command.Parameters.AddWithValue("@PadronId", padronId);
            command.Parameters.AddWithValue("@EmpresaId", empresaId);
            command.Parameters.AddWithValue("@Situacion", queda);

            var rows = await command.ExecuteNonQueryAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return rows > 0;
        }
        catch
        {
            if (tx.Connection is not null)
            {
                await tx.RollbackAsync(cancellationToken);
            }
            throw;
        }
    }

    private static Padron Map(SqlDataReader reader)
    {
        return new Padron
        {
            PadronId = reader.GetInt32(reader.GetOrdinal("PadronId")),
            EmpresaId = reader.GetInt32(reader.GetOrdinal("EmpresaId")),
            Puesto = reader.GetString(reader.GetOrdinal("Puesto")),
            Reg = reader.IsDBNull(reader.GetOrdinal("Reg")) ? null : reader.GetInt32(reader.GetOrdinal("Reg")),
            PisoId = reader.IsDBNull(reader.GetOrdinal("PisoId")) ? null : reader.GetInt32(reader.GetOrdinal("PisoId")),
            PisoNombre = reader.IsDBNull(reader.GetOrdinal("PisoNombre")) ? null : reader.GetString(reader.GetOrdinal("PisoNombre")),
            PisoTexto = reader.IsDBNull(reader.GetOrdinal("PisoTexto")) ? null : reader.GetString(reader.GetOrdinal("PisoTexto")),
            Nombre = reader.GetString(reader.GetOrdinal("Nombre")),
            Situacion = reader.IsDBNull(reader.GetOrdinal("Situacion")) ? null : reader.GetString(reader.GetOrdinal("Situacion")),
            Ruc = reader.IsDBNull(reader.GetOrdinal("Ruc")) ? null : reader.GetString(reader.GetOrdinal("Ruc")),
            Dni = reader.IsDBNull(reader.GetOrdinal("Dni")) ? null : reader.GetString(reader.GetOrdinal("Dni")),
            RepresentanteLegal = reader.IsDBNull(reader.GetOrdinal("RepresentanteLegal")) ? null : reader.GetString(reader.GetOrdinal("RepresentanteLegal")),
            Telefono = reader.IsDBNull(reader.GetOrdinal("Telefono")) ? null : reader.GetString(reader.GetOrdinal("Telefono")),
            Celular = reader.IsDBNull(reader.GetOrdinal("Celular")) ? null : reader.GetString(reader.GetOrdinal("Celular")),
            Fax = reader.IsDBNull(reader.GetOrdinal("Fax")) ? null : reader.GetString(reader.GetOrdinal("Fax")),
            Direccion = reader.IsDBNull(reader.GetOrdinal("Direccion")) ? null : reader.GetString(reader.GetOrdinal("Direccion")),
            NumeroPartida = reader.IsDBNull(reader.GetOrdinal("NumeroPartida")) ? null : reader.GetString(reader.GetOrdinal("NumeroPartida")),
            NumeroCarnet = reader.IsDBNull(reader.GetOrdinal("NumeroCarnet")) ? null : reader.GetString(reader.GetOrdinal("NumeroCarnet")),
            Observaciones = reader.IsDBNull(reader.GetOrdinal("Observaciones")) ? null : reader.GetString(reader.GetOrdinal("Observaciones")),
            Metraje = reader.IsDBNull(reader.GetOrdinal("Metraje")) ? null : reader.GetDecimal(reader.GetOrdinal("Metraje")),
            PagoMensual = reader.IsDBNull(reader.GetOrdinal("PagoMensual")) ? null : reader.GetDecimal(reader.GetOrdinal("PagoMensual")),
            FechaInicio = reader.IsDBNull(reader.GetOrdinal("FechaInicio")) ? null : reader.GetDateTime(reader.GetOrdinal("FechaInicio")),
            FechaFin = reader.IsDBNull(reader.GetOrdinal("FechaFin")) ? null : reader.GetDateTime(reader.GetOrdinal("FechaFin")),
            NumeroMeses = reader.IsDBNull(reader.GetOrdinal("NumeroMeses")) ? null : reader.GetDecimal(reader.GetOrdinal("NumeroMeses")),
            Orden = reader.IsDBNull(reader.GetOrdinal("Orden")) ? null : reader.GetInt32(reader.GetOrdinal("Orden")),
            Moneda = reader.IsDBNull(reader.GetOrdinal("Moneda")) ? null : reader.GetString(reader.GetOrdinal("Moneda")),
            Libre = reader.IsDBNull(reader.GetOrdinal("Libre")) ? null : reader.GetString(reader.GetOrdinal("Libre")),
            CancelaAlquiler = reader.IsDBNull(reader.GetOrdinal("CancelaAlquiler")) ? null : reader.GetString(reader.GetOrdinal("CancelaAlquiler")),
            CancelaMantenimiento = reader.IsDBNull(reader.GetOrdinal("CancelaMantenimiento")) ? null : reader.GetString(reader.GetOrdinal("CancelaMantenimiento")),
            Upe = reader.IsDBNull(reader.GetOrdinal("Upe")) ? null : reader.GetString(reader.GetOrdinal("Upe")),
            TiendaId = reader.IsDBNull(reader.GetOrdinal("TiendaId")) ? null : reader.GetInt32(reader.GetOrdinal("TiendaId")),
            InquilinoId = reader.IsDBNull(reader.GetOrdinal("InquilinoId")) ? null : reader.GetInt32(reader.GetOrdinal("InquilinoId")),
            Activo = ParseActivo(reader),
            Version = ControlDeVersion.Leer(reader),
        };
    }

    private static bool ParseActivo(SqlDataReader reader)
    {
        var ordinal = reader.GetOrdinal("ActivoRaw");
        if (reader.IsDBNull(ordinal))
        {
            return true;
        }

        var raw = reader.GetString(ordinal).Trim();
        if (string.IsNullOrEmpty(raw))
        {
            return true;
        }

        return !raw.Equals("N", StringComparison.OrdinalIgnoreCase)
            && !raw.Equals("0", StringComparison.OrdinalIgnoreCase)
            && !raw.Equals("FALSE", StringComparison.OrdinalIgnoreCase);
    }

    private static void AddUpsertParameters(SqlCommand command, int empresaId, PadronSaveModel model, bool isUpdate)
    {
        static object DbValueStruct<T>(T? value) where T : struct => value.HasValue ? value.Value : DBNull.Value;
        static object DbValueString(string? value) => value is null ? DBNull.Value : value;

        command.Parameters.AddWithValue("@Puesto", model.Puesto.Trim());
        command.Parameters.AddWithValue("@Nombre", model.Nombre.Trim());
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@Estado", true);
        command.Parameters.AddWithValue("@FechaCreacion", DateTime.UtcNow);
        command.Parameters.AddWithValue("@FechaModificacion", isUpdate ? DateTime.UtcNow : (object)DBNull.Value);

        command.Parameters.AddWithValue("@PisoId", DbValueStruct(model.PisoId));
        command.Parameters.AddWithValue("@PisoTexto", DbValueString(model.PisoTexto));
        command.Parameters.AddWithValue("@Dni", DbValueString(model.Dni));
        command.Parameters.AddWithValue("@Ruc", DbValueString(model.Ruc));
        command.Parameters.AddWithValue("@Direccion", DbValueString(model.Direccion));
        command.Parameters.AddWithValue("@Telefono", DbValueString(model.Telefono));
        command.Parameters.AddWithValue("@Celular", DbValueString(model.Celular));
        command.Parameters.AddWithValue("@Email", DbValueString(model.Email));
        command.Parameters.AddWithValue("@Observaciones", DbValueString(model.Observaciones));
        command.Parameters.AddWithValue("@Observaciones1", DbValueString(model.Observaciones1));
        command.Parameters.AddWithValue("@MontoAlquiler", model.MontoAlquiler ?? 0m);
        command.Parameters.AddWithValue("@Metraje", DbValueStruct(model.Metraje));
        command.Parameters.AddWithValue("@FechaInicio", DbValueStruct(model.FechaInicio));
        command.Parameters.AddWithValue("@FechaFin", DbValueStruct(model.FechaFin));
        command.Parameters.AddWithValue("@NumeroCarnet", DbValueString(model.NumeroCarnet));
        command.Parameters.AddWithValue("@Situacion", DbValueString(model.Situacion));
        command.Parameters.AddWithValue("@Reg", DbValueStruct(model.Reg));
        command.Parameters.AddWithValue("@NumeroPartida", DbValueString(model.NumeroPartida));
        command.Parameters.AddWithValue("@RepresentanteLegal", DbValueString(model.RepresentanteLegal));
        command.Parameters.AddWithValue("@Fax", DbValueString(model.Fax));
        command.Parameters.AddWithValue("@Orden", DbValueStruct(model.Orden));
        command.Parameters.AddWithValue("@OrdenPuesto", DbValueString(model.OrdenPuesto));
        command.Parameters.AddWithValue("@MontoTotal", DbValueStruct(model.MontoTotal));
        command.Parameters.AddWithValue("@MontoBase", DbValueStruct(model.MontoBase));
        command.Parameters.AddWithValue("@MontoArbitrios", DbValueStruct(model.MontoArbitrios));
        command.Parameters.AddWithValue("@PagoMensual", DbValueStruct(model.PagoMensual));
        command.Parameters.AddWithValue("@Arbitrio", DbValueStruct(model.Arbitrio));
        command.Parameters.AddWithValue("@Varios", DbValueStruct(model.Varios));
        command.Parameters.AddWithValue("@Diferencia", DbValueStruct(model.Diferencia));
        command.Parameters.AddWithValue("@NumeroMeses", DbValueStruct(model.NumeroMeses));
        command.Parameters.AddWithValue("@FechaInicioMes", DbValueStruct(model.FechaInicioMes));
        command.Parameters.AddWithValue("@Mes", DbValueString(model.Mes));
        command.Parameters.AddWithValue("@Anno", DbValueStruct(model.Anno));
        command.Parameters.AddWithValue("@Luz", DbValueStruct(model.Luz));
        command.Parameters.AddWithValue("@LecturaAnterior", DbValueStruct(model.LecturaAnterior));
        command.Parameters.AddWithValue("@LecturaActual", DbValueStruct(model.LecturaActual));
        command.Parameters.AddWithValue("@Consumo", DbValueStruct(model.Consumo));
        command.Parameters.AddWithValue("@MarcaLuz", DbValueString(model.MarcaLuz));
        command.Parameters.AddWithValue("@ReciboLuz", DbValueString(model.ReciboLuz));
        command.Parameters.AddWithValue("@LecturaAnterior1", DbValueStruct(model.LecturaAnterior1));
        command.Parameters.AddWithValue("@LecturaActual1", DbValueStruct(model.LecturaActual1));
        command.Parameters.AddWithValue("@ConsumoAgua", DbValueStruct(model.ConsumoAgua));
        command.Parameters.AddWithValue("@CargoFijo", DbValueStruct(model.CargoFijo));
        command.Parameters.AddWithValue("@Redondeo", DbValueStruct(model.Redondeo));
        command.Parameters.AddWithValue("@TotalFactura", DbValueStruct(model.TotalFactura));
        command.Parameters.AddWithValue("@CancelaAlquiler", DbValueString(model.CancelaAlquiler));
        command.Parameters.AddWithValue("@CancelaMantenimiento", DbValueString(model.CancelaMantenimiento));
        command.Parameters.AddWithValue("@Marca", DbValueString(model.Marca));
        command.Parameters.AddWithValue("@Activo", model.Activo ?? string.Empty);
        command.Parameters.AddWithValue("@Moneda", DbValueString(model.Moneda));
        // Un contrato se guarda sin marca de libre aunque la pantalla mande «S» o «N» (B-65).
        command.Parameters.AddWithValue("@Libre", DbValueString(ReglasTiendaLibre.ValorAGuardar(model.Libre, model.Nombre, model.Situacion)));
        command.Parameters.AddWithValue("@Upe", DbValueString(model.Upe));
        command.Parameters.AddWithValue("@TiendaId", DbValueStruct(model.TiendaId));
        command.Parameters.AddWithValue("@InquilinoId", DbValueStruct(model.InquilinoId));
    }
}
