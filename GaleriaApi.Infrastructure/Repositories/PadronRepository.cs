using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System.Text;

namespace GaleriaApi.Infrastructure.Repositories;

public sealed class PadronRepository : BaseRepository, IPadronRepository
{
    public PadronRepository(IConfiguration configuration) : base(configuration)
    {
    }

    public async Task<IReadOnlyList<Padron>> ListarPorEmpresaAsync(int empresaId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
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
                p.CancelaAlquiler,
                p.CancelaMantenimiento,
                p.Upe,
                p.InquilinoId,
                p.TiendaId,
                p.Activo AS ActivoRaw
            FROM dbo.PadronActivo p WITH (NOLOCK)
            LEFT JOIN dbo.Piso piso WITH (NOLOCK) ON piso.PisoId = p.PisoId
            LEFT JOIN dbo.Inquilino i WITH (NOLOCK) ON i.InquilinoId = p.InquilinoId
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
                    p.CancelaAlquiler,
                    p.CancelaMantenimiento,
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
        const string sql = """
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
                p.CancelaAlquiler,
                p.CancelaMantenimiento,
                p.Upe,
                p.InquilinoId,
                p.TiendaId,
                p.Activo AS ActivoRaw
            FROM dbo.PadronActivo p WITH (NOLOCK)
            LEFT JOIN dbo.Piso piso WITH (NOLOCK) ON piso.PisoId = p.PisoId
            LEFT JOIN dbo.Inquilino i WITH (NOLOCK) ON i.InquilinoId = p.InquilinoId
            WHERE p.EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Puesto, '')))) = @Puesto
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Dni, '')))) = @Dni
              AND UPPER(LTRIM(RTRIM(ISNULL(p.CancelaAlquiler, '')))) = 'PENDIENTE'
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
            var situacion = string.IsNullOrWhiteSpace(model.Situacion) ? "ACTUAL" : model.Situacion.Trim().ToUpperInvariant();
            var esLibre = situacion == "LIBRE" || string.Equals(model.Nombre?.Trim(), "LIBRE", StringComparison.OrdinalIgnoreCase);

            ContratoDeTienda? vigente = null;
            var cierraAnterior = false;
            if (!esLibre && puesto.Length > 0)
            {
                await TomarCandadoAsync(connection, tx, CandadoTienda(empresaId, puesto), cancellationToken);
                vigente = await UltimoContratoDeLaTiendaAsync(connection, tx, empresaId, puesto, excluirPadronId: null, cancellationToken);
            }

            if (vigente is not null)
            {
                if (model.FechaInicio is null)
                {
                    throw new ArgumentException(
                        $"La tienda {puesto} tiene un contrato vigente hasta el {vigente.FechaFin:dd/MM/yyyy}: indique desde qué fecha empieza el contrato nuevo.");
                }

                var motivo = ContratoSiguiente.MotivoSuperposicion(puesto, vigente.FechaFin, model.FechaInicio.Value);
                if (motivo is not null)
                {
                    throw new ContratoEnConflictoException(motivo);
                }

                (situacion, cierraAnterior) = ContratoSiguiente.EstadoAlCrear(model.FechaInicio.Value, HoraPeru.Hoy());
            }

            await using var command = new SqlCommand(SqlAlta, connection, tx);
            AddUpsertParameters(command, empresaId, model, isUpdate: false);
            command.Parameters["@Situacion"].Value = situacion;

            var result = await command.ExecuteScalarAsync(cancellationToken);
            var padronId = result is int id ? id : Convert.ToInt32(result);

            if (vigente is not null && cierraAnterior)
            {
                await CerrarContratoAsync(connection, tx, empresaId, vigente.PadronId, cancellationToken);
            }

            await tx.CommitAsync(cancellationToken);
            return new AltaContrato(padronId, situacion, vigente?.PadronId, vigente?.Reg, vigente?.FechaFin, cierraAnterior);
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

    /// <summary>Contrato de una tienda que manda para el siguiente: el vigente o el a futuro que termina último.</summary>
    private sealed record ContratoDeTienda(int PadronId, int? Reg, DateTime? FechaInicio, DateTime? FechaFin, string Situacion);

    private static string CandadoTienda(int empresaId, string puesto) => $"contrato:{empresaId}:{puesto.Trim().ToUpperInvariant()}";

    /// <summary>
    /// El contrato vigente (ACTUAL) o a futuro (FUTURO) de la tienda que termina último: el siguiente tiene que
    /// empezar cuando termine ese. Los LIBRE, dados de baja (Activo N) y borrados no cuentan.
    /// </summary>
    private static async Task<ContratoDeTienda?> UltimoContratoDeLaTiendaAsync(
        SqlConnection connection, SqlTransaction tx, int empresaId, string puesto, int? excluirPadronId, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP 1 PadronId, Reg, FechaInicio, FechaFin, UPPER(LTRIM(RTRIM(ISNULL(Situacion, ''))))
            FROM dbo.Padron WITH (UPDLOCK, ROWLOCK)
            WHERE EmpresaId = @EmpresaId
              AND BorradoLogico = 0
              AND ISNULL(Activo, '') <> 'N'
              AND LTRIM(RTRIM(Puesto)) = @Puesto
              AND UPPER(LTRIM(RTRIM(ISNULL(Nombre, '')))) <> 'LIBRE'
              AND UPPER(LTRIM(RTRIM(ISNULL(Situacion, '')))) IN ('ACTUAL', 'FUTURO')
              AND (@Excluir IS NULL OR PadronId <> @Excluir)
            ORDER BY CASE WHEN FechaFin IS NULL THEN 0 ELSE 1 END, FechaFin DESC, PadronId DESC;
            """, connection, tx);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Puesto", puesto.Trim());
        cmd.Parameters.AddWithValue("@Excluir", (object?)excluirPadronId ?? DBNull.Value);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
        {
            return null;
        }

        return new ContratoDeTienda(
            r.GetInt32(0),
            r.IsDBNull(1) ? null : r.GetInt32(1),
            r.IsDBNull(2) ? null : r.GetDateTime(2),
            r.IsDBNull(3) ? null : r.GetDateTime(3),
            r.GetString(4));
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
                    connection, tx, empresaId, padronId, guardado, puesto, pedida, model.FechaInicio, model.FechaFin, cancellationToken);
            }

            await using var command = new SqlCommand(sql, connection, tx);
            AddUpsertParameters(command, empresaId, model, isUpdate: true);
            command.Parameters.AddWithValue("@PadronId", padronId);
            command.Parameters["@Situacion"].Value = (object?)situacion ?? DBNull.Value;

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
        string Puesto, string Situacion, DateTime? FechaInicio, DateTime? FechaFin, string Nombre, string? Activo);

    private static async Task<ContratoGuardado?> LeerContratoAsync(
        SqlConnection connection, SqlTransaction tx, int empresaId, int padronId, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT LTRIM(RTRIM(ISNULL(Puesto, ''))), UPPER(LTRIM(RTRIM(ISNULL(Situacion, '')))), FechaInicio, FechaFin,
                   LTRIM(RTRIM(ISNULL(Nombre, ''))), NULLIF(LTRIM(RTRIM(Activo)), '')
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
            r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5));
    }

    /// <summary>
    /// Al editar un contrato o cambiar su situación se cuida lo mismo que en el alta: en una tienda no se cruzan las
    /// fechas de dos contratos vigentes o a futuro, ni hay dos ACTUAL a la vez. Un contrato a futuro sigue FUTURO
    /// hasta su inicio; si su inicio ya llegó pasa a ACTUAL y deja VENCIDO al anterior. Si no cambian la tienda, las
    /// fechas ni la situación, no se revisa nada (para no trabar la edición de datos antiguos).
    /// </summary>
    /// <returns>La situación con que queda el contrato.</returns>
    /// <exception cref="InvalidOperationException">El cambio dejaría dos contratos cruzados o dos vigentes.</exception>
    private static async Task<string> SituacionQueQuedaAsync(
        SqlConnection connection, SqlTransaction tx, int empresaId, int padronId, ContratoGuardado guardado,
        string puesto, string pedida, DateTime? inicio, DateTime? fin, CancellationToken ct)
    {
        var mismoPuesto = string.Equals(guardado.Puesto, puesto, StringComparison.OrdinalIgnoreCase);
        if (mismoPuesto && guardado.Situacion == pedida
            && guardado.FechaInicio?.Date == inicio?.Date && guardado.FechaFin?.Date == fin?.Date)
        {
            return pedida;
        }

        await using (var cmd = new SqlCommand("""
            SELECT TOP 1 Reg, FechaInicio, FechaFin, UPPER(LTRIM(RTRIM(ISNULL(Situacion, ''))))
            FROM dbo.Padron WITH (UPDLOCK, ROWLOCK)
            WHERE EmpresaId = @EmpresaId
              AND BorradoLogico = 0
              AND ISNULL(Activo, '') <> 'N'
              AND LTRIM(RTRIM(Puesto)) = @Puesto
              AND PadronId <> @PadronId
              AND UPPER(LTRIM(RTRIM(ISNULL(Nombre, '')))) <> 'LIBRE'
              AND UPPER(LTRIM(RTRIM(ISNULL(Situacion, '')))) IN ('ACTUAL', 'FUTURO')
              AND (FechaInicio IS NULL OR @Fin IS NULL OR CAST(FechaInicio AS date) < @Fin)
              AND (FechaFin IS NULL OR @Inicio IS NULL OR CAST(FechaFin AS date) > @Inicio)
            ORDER BY FechaInicio;
            """, connection, tx))
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            cmd.Parameters.AddWithValue("@PadronId", padronId);
            cmd.Parameters.AddWithValue("@Puesto", puesto);
            cmd.Parameters.Add("@Inicio", System.Data.SqlDbType.Date).Value = (object?)inicio?.Date ?? DBNull.Value;
            cmd.Parameters.Add("@Fin", System.Data.SqlDbType.Date).Value = (object?)fin?.Date ?? DBNull.Value;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                var reg = r.IsDBNull(0) ? "sin Reg" : r.GetInt32(0).ToString();
                var desde = r.IsDBNull(1) ? "sin inicio" : r.GetDateTime(1).ToString("dd/MM/yyyy");
                var hasta = r.IsDBNull(2) ? "sin fin" : r.GetDateTime(2).ToString("dd/MM/yyyy");
                throw new ContratoEnConflictoException(
                    $"Las fechas se cruzan con las del contrato Reg {reg} de la tienda {puesto} ({desde} – {hasta}, {r.GetString(3)}): " +
                    "un contrato tiene que empezar cuando termina el otro. Para sumar meses al vigente use «Ampliar o renovar» → «Ampliar este contrato (adenda)».");
            }
        }

        var otroActual = await OtroActualDeLaTiendaAsync(connection, tx, empresaId, puesto, padronId, ct);
        if (pedida == ContratoSiguiente.Futuro || guardado.Situacion == ContratoSiguiente.Futuro)
        {
            if (inicio is null)
            {
                throw new InvalidOperationException("Indique desde qué fecha empieza el contrato a futuro.");
            }

            if (otroActual is null)
            {
                // Sin otro vigente en la tienda, este es el vigente.
                return ContratoSiguiente.Actual;
            }

            if (otroActual.FechaFin is { } finOtro && finOtro.Date <= inicio.Value.Date)
            {
                if (inicio.Value.Date > HoraPeru.Hoy())
                {
                    if (pedida == ContratoSiguiente.Actual)
                    {
                        throw new ContratoEnConflictoException(
                            $"El contrato empieza el {inicio:dd/MM/yyyy} y hasta entonces la tienda {puesto} tiene vigente el Reg " +
                            $"{otroActual.Reg?.ToString() ?? "sin Reg"}: queda a futuro y ese día pasa solo a ACTUAL. Si tiene que " +
                            "empezar antes, cambie su fecha de inicio.");
                    }

                    return ContratoSiguiente.Futuro;
                }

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
           "Para el contrato siguiente use «Renovar» o regístrelo para que empiece cuando termine el vigente.";

    /// <summary>Otro contrato ACTUAL de la tienda (el que termina último), sin contar el que se edita.</summary>
    private static async Task<ContratoDeTienda?> OtroActualDeLaTiendaAsync(
        SqlConnection connection, SqlTransaction tx, int empresaId, string puesto, int padronId, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP 1 PadronId, Reg, FechaInicio, FechaFin, UPPER(LTRIM(RTRIM(ISNULL(Situacion, ''))))
            FROM dbo.Padron WITH (UPDLOCK, ROWLOCK)
            WHERE EmpresaId = @EmpresaId
              AND BorradoLogico = 0
              AND ISNULL(Activo, '') <> 'N'
              AND LTRIM(RTRIM(Puesto)) = @Puesto
              AND PadronId <> @PadronId
              AND UPPER(LTRIM(RTRIM(ISNULL(Nombre, '')))) <> 'LIBRE'
              AND UPPER(LTRIM(RTRIM(ISNULL(Situacion, '')))) = 'ACTUAL'
            ORDER BY CASE WHEN FechaFin IS NULL THEN 0 ELSE 1 END, FechaFin DESC, PadronId DESC;
            """, connection, tx);
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Puesto", puesto);
        cmd.Parameters.AddWithValue("@PadronId", padronId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
        {
            return null;
        }

        return new ContratoDeTienda(
            r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1),
            r.IsDBNull(2) ? null : r.GetDateTime(2), r.IsDBNull(3) ? null : r.GetDateTime(3), r.GetString(4));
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

    public async Task<bool> ActualizarPagoMensualPorPadronIdAsync(int empresaId, int padronId, decimal? pagoMensual, string? moneda, CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE dbo.Padron
            SET PagoMensual = @PagoMensual,
                Moneda = @Moneda
            WHERE EmpresaId = @EmpresaId AND PadronId = @PadronId;
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);
        command.Parameters.AddWithValue("@PadronId", padronId);
        command.Parameters.AddWithValue("@PagoMensual", (object?)pagoMensual ?? DBNull.Value);
        command.Parameters.AddWithValue("@Moneda", (object?)moneda ?? DBNull.Value);

        var rows = await command.ExecuteNonQueryAsync(cancellationToken);
        return rows > 0;
    }

    public async Task<bool> EliminarAsync(int empresaId, int padronId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE dbo.Padron
            SET BorradoLogico = 1,
                FechaBorrado  = GETUTCDATE()
            WHERE PadronId = @PadronId AND EmpresaId = @EmpresaId;
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@PadronId", padronId);
        command.Parameters.AddWithValue("@EmpresaId", empresaId);

        var rows = await command.ExecuteNonQueryAsync(cancellationToken);
        return rows > 0;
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

            var inicio = (solicitud.FechaInicio ?? finAnterior ?? HoraPeru.Hoy()).Date;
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
            var superposicion = ContratoSiguiente.MotivoSuperposicion(puesto, finAnterior, inicio);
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
    /// Amplía el plazo del mismo contrato con una adenda (no crea otro Reg): suma meses desde su fin, deja el pago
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
            DateTime? fin;
            int meses;
            decimal pagoActual;
            await using (var cmd = new SqlCommand("""
                SELECT LTRIM(RTRIM(Puesto)), Reg, NULLIF(LTRIM(RTRIM(Activo)), ''), LTRIM(RTRIM(ISNULL(Nombre, ''))),
                       UPPER(LTRIM(RTRIM(ISNULL(Situacion, '')))), FechaFin, CAST(ISNULL(NumeroMeses, 0) AS int),
                       CAST(ISNULL(PagoMensual, 0) AS decimal(18,2)), NULLIF(LTRIM(RTRIM(Moneda)), ''), PisoTexto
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

            var (finAnterior, finNuevo, mesesTotal) = ContratoSiguiente.Ampliar(fin, meses, solicitud.MesesAgregados);
            var pago = solicitud.PagoMensual ?? pagoActual;
            if (pago <= 0m || pago > 999_999.99m)
            {
                throw new ArgumentException("Indique el pago mensual de los meses que se agregan.");
            }

            // La ampliación no puede cruzarse con un contrato siguiente de la misma tienda (a futuro o ya renovado).
            await using (var cmd = new SqlCommand("""
                SELECT TOP 1 Reg, FechaInicio
                FROM dbo.Padron
                WHERE EmpresaId = @EmpresaId
                  AND BorradoLogico = 0
                  AND ISNULL(Activo, '') <> 'N'
                  AND LTRIM(RTRIM(Puesto)) = @Puesto
                  AND PadronId <> @PadronId
                  AND UPPER(LTRIM(RTRIM(ISNULL(Nombre, '')))) <> 'LIBRE'
                  AND FechaInicio >= @FinAnterior
                  AND FechaInicio < @FinNuevo
                ORDER BY FechaInicio;
                """, connection, tx))
            {
                cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
                cmd.Parameters.AddWithValue("@Puesto", puesto);
                cmd.Parameters.AddWithValue("@PadronId", padronId);
                cmd.Parameters.Add("@FinAnterior", System.Data.SqlDbType.DateTime2).Value = finAnterior;
                cmd.Parameters.Add("@FinNuevo", System.Data.SqlDbType.DateTime2).Value = finNuevo;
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
                Moneda: moneda ?? "SOLES", FechaInicio: finAnterior, FechaFin: finNuevo, NumeroMeses: solicitud.MesesAgregados);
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
    /// </summary>
    public async Task<int> ActivarContratosFuturosAsync(CancellationToken cancellationToken = default)
    {
        var sql = $"""
            SET NOCOUNT ON;
            SET XACT_ABORT ON;
            DECLARE @Hoy date = {HoraPeru.SqlHoy};

            BEGIN TRANSACTION;

            DECLARE @Entran TABLE (PadronId int PRIMARY KEY, EmpresaId int NOT NULL, Puesto nvarchar(100) NOT NULL, Inicio date NOT NULL);

            INSERT INTO @Entran (PadronId, EmpresaId, Puesto, Inicio)
            SELECT x.PadronId, x.EmpresaId, x.Puesto, x.Inicio
            FROM (
                SELECT f.PadronId, f.EmpresaId, LTRIM(RTRIM(f.Puesto)) AS Puesto, CAST(f.FechaInicio AS date) AS Inicio,
                       ROW_NUMBER() OVER (PARTITION BY f.EmpresaId, LTRIM(RTRIM(f.Puesto))
                                          ORDER BY f.FechaInicio DESC, f.PadronId DESC) AS Orden
                FROM dbo.Padron f WITH (UPDLOCK, HOLDLOCK)
                WHERE f.BorradoLogico = 0
                  AND ISNULL(f.Activo, '') <> 'N'
                  AND UPPER(LTRIM(RTRIM(ISNULL(f.Situacion, '')))) = 'FUTURO'
                  AND f.FechaInicio IS NOT NULL
                  AND CAST(f.FechaInicio AS date) <= @Hoy
            ) x
            WHERE x.Orden = 1;

            -- Lo que el contrato que entra reemplaza: el vigente y los a futuro que empezaron antes que él.
            UPDATE v
            SET Situacion = 'VENCIDO',
                EstadoContrato = 'VENCIDO',
                FechaModificacion = SYSDATETIME()
            FROM dbo.Padron v
            JOIN @Entran e ON e.EmpresaId = v.EmpresaId AND LTRIM(RTRIM(v.Puesto)) = e.Puesto
            WHERE v.BorradoLogico = 0
              AND v.PadronId <> e.PadronId
              AND UPPER(LTRIM(RTRIM(ISNULL(v.Situacion, '')))) IN ('ACTUAL', 'FUTURO')
              AND (v.FechaInicio IS NULL OR CAST(v.FechaInicio AS date) < e.Inicio);

            UPDATE p
            SET Situacion = 'ACTUAL',
                EstadoContrato = 'ACTIVO',
                FechaModificacion = SYSDATETIME()
            FROM dbo.Padron p
            JOIN @Entran e ON e.PadronId = p.PadronId;

            DECLARE @Activados int = @@ROWCOUNT;
            COMMIT TRANSACTION;
            SELECT @Activados;
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var cmd = new SqlCommand(sql, connection) { CommandTimeout = 60 };
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken));
    }

    /// <summary>
    /// El contrato vigente o a futuro de la tienda que termina último (el que el contrato siguiente tiene que seguir),
    /// con el nombre del inquilino; null si la tienda no tiene ninguno.
    /// </summary>
    public async Task<ContratoVigenteDeTienda?> ObtenerVigenteDeTiendaAsync(
        int empresaId, string puesto, CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var cmd = new SqlCommand("""
            SELECT TOP 1 p.PadronId, p.Reg,
                   COALESCE(NULLIF(LTRIM(RTRIM(i.Nombre)), ''), LTRIM(RTRIM(ISNULL(p.Nombre, '')))),
                   UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))), p.FechaInicio, p.FechaFin
            FROM dbo.Padron p
            LEFT JOIN dbo.Inquilino i ON i.InquilinoId = p.InquilinoId
            WHERE p.EmpresaId = @EmpresaId
              AND p.BorradoLogico = 0
              AND ISNULL(p.Activo, '') <> 'N'
              AND LTRIM(RTRIM(p.Puesto)) = @Puesto
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Nombre, '')))) <> 'LIBRE'
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, '')))) IN ('ACTUAL', 'FUTURO')
            ORDER BY CASE WHEN p.FechaFin IS NULL THEN 0 ELSE 1 END, p.FechaFin DESC, p.PadronId DESC;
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
            r.IsDBNull(4) ? null : r.GetDateTime(4), r.IsDBNull(5) ? null : r.GetDateTime(5));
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
                        guardado.FechaInicio, guardado.FechaFin, cancellationToken);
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
            Activo = ParseActivo(reader)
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
        command.Parameters.AddWithValue("@Libre", DbValueString(model.Libre));
        command.Parameters.AddWithValue("@Upe", DbValueString(model.Upe));
        command.Parameters.AddWithValue("@TiendaId", DbValueStruct(model.TiendaId));
        command.Parameters.AddWithValue("@InquilinoId", DbValueStruct(model.InquilinoId));
    }
}
