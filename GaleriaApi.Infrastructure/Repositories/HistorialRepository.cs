using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
using GaleriaApi.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>
/// Historial de un cliente o de una tienda: solo lee. Trae todas las fichas y contratos de la galería, decide quién es
/// quién con <see cref="HistorialPersonas"/> y después busca los cobros, las cuotas, los descuentos y los memorándums de lo
/// que se pidió. Los contratos borrados o anulados también cuentan: es la historia.
/// </summary>
public sealed class HistorialRepository : BaseRepository, IHistorialRepository
{
    /// <summary>Tope de seguridad de recibos y de cuotas por ficha (los más recientes).</summary>
    private const int MaximoMovimientos = 5000;

    /// <summary>Contratos que se enlazan a la vez (cada uno lleva dos parámetros; SQL Server admite 2100).</summary>
    private const int MaximoContratosEnlazados = 800;

    public HistorialRepository(IConfiguration configuration) : base(configuration) { }

    // ── Lo que se arma una vez por consulta ──────────────────────────────────────────────────────

    private sealed record Contacto(string? Representante, string? Telefono, string? Celular, string? Direccion, string? Observaciones);

    /// <summary>Un contrato leído: la fila para reconocer a la persona y los datos del contrato ya listos.</summary>
    private sealed record FilaContrato(NodoPersona Nodo, HistorialContrato Datos, string? DniCrudo, string? RucCrudo, int? InquilinoId);

    private sealed record FilaTienda(string Codigo, string? Nombre, string? Piso, decimal? Metraje);

    private sealed class Base
    {
        public required List<FilaContrato> Contratos { get; init; }
        public required AgrupacionPersonas Agrupacion { get; init; }
        public required List<FilaTienda> Tiendas { get; init; }
        public required Dictionary<(bool EsFicha, int Id), Contacto> Contactos { get; init; }
    }

    private static string LlaveTienda(string? codigo) => (codigo ?? string.Empty).Trim().ToUpperInvariant();

    // ── Búsqueda ─────────────────────────────────────────────────────────────────────────────────

    public async Task<HistorialBusqueda> BuscarAsync(int empresaId, string texto, int maximo, CancellationToken cancellationToken = default)
    {
        await using var conn = CreateConnection();
        await conn.OpenAsync(cancellationToken);
        var datos = await CargarBaseAsync(conn, empresaId, cancellationToken);

        var personas = HistorialPersonas.Buscar(datos.Agrupacion, texto, maximo)
            .Select(HistorialPersonas.Resumen)
            .ToList();

        return new HistorialBusqueda(personas, BuscarTiendas(datos, texto, maximo));
    }

    private static IReadOnlyList<HistorialTiendaResumen> BuscarTiendas(Base datos, string texto, int maximo)
    {
        var q = Compacto(texto);
        var nombreBuscado = CuadroMantenimiento.Normalizar(texto);
        if (q.Length < 2 || maximo <= 0) return [];

        var contratosPorTienda = datos.Contratos.ToLookup(c => LlaveTienda(c.Datos.Tienda));

        // Las tiendas del maestro y las que solo aparecen en algún contrato.
        var todas = new Dictionary<string, FilaTienda>(StringComparer.Ordinal);
        foreach (var tienda in datos.Tiendas) todas.TryAdd(LlaveTienda(tienda.Codigo), tienda);
        foreach (var contrato in datos.Contratos)
        {
            var llave = LlaveTienda(contrato.Datos.Tienda);
            if (llave.Length > 0 && !todas.ContainsKey(llave))
            {
                todas[llave] = new FilaTienda(contrato.Datos.Tienda.Trim(), null, contrato.Datos.Piso, null);
            }
        }

        int? Puntaje(FilaTienda t)
        {
            var codigo = Compacto(t.Codigo);
            if (codigo == q) return 0;
            if (codigo.StartsWith(q, StringComparison.Ordinal)) return 1;
            if (codigo.Contains(q, StringComparison.Ordinal)) return 2;

            var nombre = CuadroMantenimiento.Normalizar(t.Nombre);
            return nombre.Length > 0 && nombre.Contains(nombreBuscado, StringComparison.Ordinal) ? 3 : null;
        }

        return todas.Values
            .Select(t => (Tienda: t, Puntos: Puntaje(t)))
            .Where(x => x.Puntos is not null)
            .OrderBy(x => x.Puntos)
            .ThenBy(x => x.Tienda.Codigo, StringComparer.OrdinalIgnoreCase)
            .Take(maximo)
            .Select(x =>
            {
                var contratos = contratosPorTienda[LlaveTienda(x.Tienda.Codigo)].ToList();
                var (situacion, ocupante) = HistorialPersonas.SituacionDeTienda(contratos.Select(c => c.Nodo));
                return new HistorialTiendaResumen(
                    x.Tienda.Codigo, x.Tienda.Piso, x.Tienda.Nombre, situacion, ocupante?.Nombre, contratos.Count);
            })
            .ToList();
    }

    /// <summary>El código sin guiones, espacios ni signos y en mayúsculas: «a-101» y «A 101» son la misma tienda.</summary>
    private static string Compacto(string? texto) =>
        new string((texto ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    // ── Ficha de una persona ─────────────────────────────────────────────────────────────────────

    public async Task<HistorialPersona?> ObtenerPersonaAsync(int empresaId, ClavePersona clave, CancellationToken cancellationToken = default)
    {
        await using var conn = CreateConnection();
        await conn.OpenAsync(cancellationToken);
        var datos = await CargarBaseAsync(conn, empresaId, cancellationToken);

        var grupo = datos.Agrupacion.Encontrar(clave);
        if (grupo is null) return null;

        var propios = grupo.Contratos.Select(c => c.Id).ToHashSet();
        var filas = datos.Contratos.Where(f => propios.Contains(f.Nodo.Id)).ToList();
        var pares = filas
            .Where(f => f.Datos.Reg is not null)
            .Select(f => (Tienda: f.Datos.Tienda.Trim(), Reg: f.Datos.Reg!.Value))
            .Distinct()
            .Take(MaximoContratosEnlazados)
            .ToList();

        IReadOnlyList<HistorialRecibo> recibos = [];
        IReadOnlyList<HistorialCuota> cuotas = [];
        IReadOnlyList<HistorialDescuento> descuentos = [];
        if (pares.Count > 0)
        {
            recibos = await LeerRecibosAsync(conn, empresaId, Pares(pares, "m"), cancellationToken);
            cuotas = await LeerCuotasAsync(conn, empresaId, Pares(pares, "m"), cancellationToken);
            descuentos = await LeerDescuentosAsync(conn, empresaId, Pares(pares, "d"), cancellationToken);
        }

        // Las cartas se guardan con la clave del contrato al emitirlas: la de cada contrato de la persona y la de su ficha.
        var claves = filas
            .Select(f => MemorandumCartas.ClaveInquilino(f.InquilinoId, f.DniCrudo, f.RucCrudo, f.Datos.Inquilino))
            .Append(grupo.Clave)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var memorandums = await LeerMemorandumsPorClaveAsync(conn, empresaId, claves, cancellationToken);

        var contratos = ArmarContratos(datos, filas, recibos, cuotas);
        var contacto = ContactoDe(datos, grupo);

        return new HistorialPersona
        {
            Clave = grupo.Clave,
            InquilinoId = grupo.InquilinoId,
            Nombre = grupo.Nombre,
            Dni = grupo.Dni,
            Ruc = grupo.Ruc,
            Ce = grupo.Ce,
            RepresentanteLegal = contacto.Representante,
            Telefono = contacto.Telefono,
            Celular = contacto.Celular,
            Direccion = contacto.Direccion,
            Observaciones = contacto.Observaciones,
            Resumen = HistorialPersonas.Resumir(contratos, recibos, cuotas),
            Contratos = contratos,
            Recibos = recibos,
            Cuotas = cuotas,
            Descuentos = descuentos,
            Memorandums = memorandums,
            PorAnno = HistorialPersonas.CobradoPorAnno(recibos),
        };
    }

    /// <summary>Los datos de contacto: los de su ficha y, donde falte alguno, los del contrato más reciente que lo tenga.</summary>
    private static Contacto ContactoDe(Base datos, GrupoPersona grupo)
    {
        var contactos = grupo.Nodos
            .Select(n => datos.Contactos.GetValueOrDefault((n.EsFicha, n.Id)))
            .Where(c => c is not null)
            .Select(c => c!)
            .ToList();

        string? Primero(Func<Contacto, string?> campo) => contactos.Select(campo).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

        return new Contacto(
            Primero(c => c.Representante), Primero(c => c.Telefono), Primero(c => c.Celular),
            Primero(c => c.Direccion), Primero(c => c.Observaciones));
    }

    // ── Ficha de una tienda ──────────────────────────────────────────────────────────────────────

    public async Task<HistorialTienda?> ObtenerTiendaAsync(int empresaId, string codigo, CancellationToken cancellationToken = default)
    {
        var llave = LlaveTienda(codigo);
        if (llave.Length == 0) return null;

        await using var conn = CreateConnection();
        await conn.OpenAsync(cancellationToken);
        var datos = await CargarBaseAsync(conn, empresaId, cancellationToken);

        var maestro = datos.Tiendas.FirstOrDefault(t => LlaveTienda(t.Codigo) == llave);
        var filas = datos.Contratos.Where(f => LlaveTienda(f.Datos.Tienda) == llave).ToList();
        if (maestro is null && filas.Count == 0) return null;

        var nombreTienda = maestro?.Codigo ?? filas[0].Datos.Tienda.Trim();
        var recibos = await LeerRecibosAsync(conn, empresaId, PorTienda(nombreTienda, "m"), cancellationToken);
        var cuotas = await LeerCuotasAsync(conn, empresaId, PorTienda(nombreTienda, "m"), cancellationToken);
        var descuentos = await LeerDescuentosAsync(conn, empresaId, PorTienda(nombreTienda, "d"), cancellationToken);
        var memorandums = await LeerMemorandumsPorTiendaAsync(conn, empresaId, nombreTienda, cancellationToken);

        var contratos = ArmarContratos(datos, filas, recibos, cuotas);
        var (situacion, ocupante) = HistorialPersonas.SituacionDeTienda(filas.Select(f => f.Nodo));

        return new HistorialTienda
        {
            Codigo = nombreTienda,
            Piso = maestro?.Piso ?? filas.Select(f => f.Datos.Piso).FirstOrDefault(p => !string.IsNullOrWhiteSpace(p)),
            Nombre = maestro?.Nombre,
            Metraje = maestro?.Metraje,
            Situacion = situacion,
            OcupadaPor = ocupante?.Nombre,
            ClaveOcupante = ocupante is null ? null : datos.Agrupacion.ClaveDeContrato(ocupante.Id),
            Resumen = HistorialPersonas.Resumir(contratos, recibos, cuotas),
            Contratos = contratos,
            Recibos = recibos,
            Cuotas = cuotas,
            Descuentos = descuentos,
            Memorandums = memorandums,
            PorAnno = HistorialPersonas.CobradoPorAnno(recibos),
        };
    }

    /// <summary>Los contratos con la clave de su persona y con lo que cobraron y deben, del más reciente al más antiguo.</summary>
    private static IReadOnlyList<HistorialContrato> ArmarContratos(
        Base datos, IEnumerable<FilaContrato> filas, IReadOnlyList<HistorialRecibo> recibos, IReadOnlyList<HistorialCuota> cuotas)
    {
        var conClave = filas
            .Select(f => f.Datos with { ClavePersona = datos.Agrupacion.ClaveDeContrato(f.Nodo.Id) ?? string.Empty })
            .ToList();

        return HistorialPersonas.ConMovimientos(conClave, recibos, cuotas)
            .OrderByDescending(c => c.Inicio ?? DateTime.MinValue)
            .ThenByDescending(c => c.Reg ?? 0)
            .ThenByDescending(c => c.PadronId)
            .ToList();
    }

    // ── Fichas, contratos y tiendas ──────────────────────────────────────────────────────────────

    private async Task<Base> CargarBaseAsync(SqlConnection conn, int empresaId, CancellationToken ct)
    {
        // Las tablas de contratos anulados, renovaciones, adendas y memorándums, y las del descuento aplicado.
        await EsquemaFase2.AsegurarAsync(conn, ct);
        await EsquemaDescuentos.AsegurarAsync(conn, ct);

        var contactos = new Dictionary<(bool EsFicha, int Id), Contacto>();
        var nodos = new List<NodoPersona>();
        var contratos = new List<FilaContrato>();

        // 1. Contratos del padrón, con lo suyo: adendas, renovación y anulación. Las filas «LIBRE» no son de nadie.
        await using (var cmd = new SqlCommand("""
            SELECT p.PadronId,
                   LTRIM(RTRIM(ISNULL(p.Puesto, '')))                                              AS Puesto,
                   p.Reg,
                   p.InquilinoId,
                   COALESCE(NULLIF(LTRIM(RTRIM(i.Nombre)), ''), NULLIF(LTRIM(RTRIM(p.Nombre)), ''), '') AS Nombre,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.DNI)), ''), NULLIF(LTRIM(RTRIM(i.Dni)), ''))      AS Dni,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.RUC)), ''), NULLIF(LTRIM(RTRIM(i.Ruc)), ''))      AS Ruc,
                   NULLIF(LTRIM(RTRIM(i.Ce)), '')                                                  AS Ce,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.RepresentanteLegal)), ''),
                            NULLIF(LTRIM(RTRIM(i.RepresentanteLegal)), ''))                        AS Representante,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.Telefono)), ''), NULLIF(LTRIM(RTRIM(i.Telefono)), '')) AS Telefono,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.Celular)), ''), NULLIF(LTRIM(RTRIM(i.Celular)), ''))   AS Celular,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.Direccion)), ''), NULLIF(LTRIM(RTRIM(i.Direccion)), '')) AS Direccion,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.Observaciones)), ''), NULLIF(LTRIM(RTRIM(i.Observaciones)), '')) AS Observaciones,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.PisoTexto)), ''), NULLIF(LTRIM(RTRIM(pi.Nombre)), '')) AS Piso,
                   UPPER(LTRIM(RTRIM(ISNULL(p.Situacion, ''))))                                    AS Situacion,
                   UPPER(LTRIM(RTRIM(ISNULL(p.EstadoContrato, ''))))                               AS EstadoContrato,
                   UPPER(LTRIM(RTRIM(ISNULL(p.Activo, ''))))                                       AS Activo,
                   CAST(ISNULL(p.BorradoLogico, 0) AS bit)                                         AS Borrado,
                   p.FechaInicio, p.FechaFin, p.NumeroMeses,
                   CAST(ISNULL(p.PagoMensual, 0) AS decimal(18,2))                                 AS PagoMensual,
                   p.Moneda,
                   (SELECT COUNT(*) FROM dbo.ContratoAmpliacion a
                     WHERE a.EmpresaId = p.EmpresaId AND a.PadronId = p.PadronId)                  AS Adendas,
                   (SELECT TOP 1 r.RegAnterior FROM dbo.ContratoRenovacion r
                     WHERE r.EmpresaId = p.EmpresaId AND r.PadronNuevoId = p.PadronId
                     ORDER BY r.ContratoRenovacionId DESC)                                         AS RenovadoDe,
                   (SELECT TOP 1 r.RegNuevo FROM dbo.ContratoRenovacion r
                     WHERE r.EmpresaId = p.EmpresaId AND r.PadronAnteriorId = p.PadronId
                     ORDER BY r.ContratoRenovacionId DESC)                                         AS RenovadoPor,
                   an.FechaRegistro AS AnuladoEl, an.Usuario AS AnuladoPor, an.Motivo AS MotivoAnulacion
            FROM dbo.Padron p
            LEFT JOIN dbo.Inquilino i ON i.InquilinoId = p.InquilinoId
            LEFT JOIN dbo.Piso pi ON pi.PisoId = p.PisoId
            OUTER APPLY (
                SELECT TOP 1 x.FechaRegistro, x.Usuario, x.Motivo
                FROM dbo.ContratoAnulacion x
                WHERE x.EmpresaId = p.EmpresaId AND x.PadronId = p.PadronId
                ORDER BY x.ContratoAnulacionId DESC
            ) an
            WHERE p.EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(ISNULL(p.Nombre, '')))) <> 'LIBRE'
            ORDER BY p.PadronId;
            """, conn) { CommandTimeout = 60 })
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var padronId = Convert.ToInt32(r.GetValue(0));
                var puesto = r.GetString(1);
                var reg = Entero(r, 2);
                var inquilinoId = Entero(r, 3);
                var nombre = r.GetString(4);
                var dni = Texto(r, 5);
                var ruc = Texto(r, 6);
                var estado = HistorialPersonas.EstadoDe(Texto(r, 14), Texto(r, 15), r.GetBoolean(17), Texto(r, 16));
                var inicio = Fecha(r, 18);

                var nodo = new NodoPersona(
                    EsFicha: false, Id: padronId, InquilinoId: inquilinoId, Nombre: nombre, Dni: dni, Ruc: ruc, Ce: Texto(r, 7),
                    Representante: Texto(r, 8), Inicio: inicio, Fin: Fecha(r, 19), Puesto: puesto, Estado: estado);
                nodos.Add(nodo);
                contactos[(false, padronId)] = new Contacto(Texto(r, 8), Texto(r, 9), Texto(r, 10), Texto(r, 11), Texto(r, 12));

                contratos.Add(new FilaContrato(
                    nodo,
                    new HistorialContrato
                    {
                        PadronId = padronId,
                        Reg = reg,
                        Tienda = puesto,
                        Piso = Texto(r, 13),
                        Inquilino = nombre,
                        Documento = dni ?? ruc,
                        Estado = estado,
                        Inicio = inicio,
                        Fin = Fecha(r, 19),
                        Meses = Entero(r, 20),
                        PagoMensual = r.GetDecimal(21),
                        Moneda = Monedas.Normalizar(Texto(r, 22)),
                        Adendas = Convert.ToInt32(r.GetValue(23)),
                        RenovadoDe = Entero(r, 24),
                        RenovadoPor = Entero(r, 25),
                        AnuladoEl = Fecha(r, 26),
                        AnuladoPor = Texto(r, 27),
                        MotivoAnulacion = Texto(r, 28),
                    },
                    dni, ruc, inquilinoId));
            }
        }

        // 2. Fichas de inquilino: casi todas están sin contrato y aun así se buscan.
        await using (var cmd = new SqlCommand("""
            SELECT i.InquilinoId, i.Nombre, NULLIF(LTRIM(RTRIM(i.Dni)), ''), NULLIF(LTRIM(RTRIM(i.Ruc)), ''),
                   NULLIF(LTRIM(RTRIM(i.Ce)), ''), NULLIF(LTRIM(RTRIM(i.RepresentanteLegal)), ''),
                   NULLIF(LTRIM(RTRIM(i.Telefono)), ''), NULLIF(LTRIM(RTRIM(i.Celular)), ''),
                   NULLIF(LTRIM(RTRIM(i.Direccion)), ''), NULLIF(LTRIM(RTRIM(i.Observaciones)), '')
            FROM dbo.Inquilino i
            WHERE i.EmpresaId = @EmpresaId
              AND UPPER(LTRIM(RTRIM(ISNULL(i.Nombre, '')))) <> 'LIBRE'
            ORDER BY i.InquilinoId;
            """, conn) { CommandTimeout = 60 })
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var id = Convert.ToInt32(r.GetValue(0));
                nodos.Add(new NodoPersona(
                    EsFicha: true, Id: id, InquilinoId: id, Nombre: r.GetString(1).Trim(), Dni: Texto(r, 2), Ruc: Texto(r, 3),
                    Ce: Texto(r, 4), Representante: Texto(r, 5), Inicio: null, Fin: null, Puesto: null, Estado: null));
                contactos[(true, id)] = new Contacto(Texto(r, 5), Texto(r, 6), Texto(r, 7), Texto(r, 8), Texto(r, 9));
            }
        }

        // 3. Tiendas del maestro.
        var tiendas = new List<FilaTienda>();
        await using (var cmd = new SqlCommand("""
            SELECT LTRIM(RTRIM(ISNULL(t.Codigo, ''))), NULLIF(LTRIM(RTRIM(t.Nombre)), ''),
                   COALESCE(NULLIF(LTRIM(RTRIM(t.PisoTexto)), ''), NULLIF(LTRIM(RTRIM(pe.Nombre)), '')),
                   t.Metraje
            FROM dbo.Tienda t
            LEFT JOIN dbo.Piso pe ON pe.PisoId = t.PisoId
            WHERE t.EmpresaId = @EmpresaId
            ORDER BY t.Codigo;
            """, conn) { CommandTimeout = 60 })
        {
            cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var codigo = r.GetString(0);
                if (codigo.Length == 0) continue;
                tiendas.Add(new FilaTienda(codigo, Texto(r, 1), Texto(r, 2), r.IsDBNull(3) ? null : Convert.ToDecimal(r.GetValue(3))));
            }
        }

        return new Base
        {
            Contratos = contratos,
            Agrupacion = HistorialPersonas.Agrupar(nodos),
            Tiendas = tiendas,
            Contactos = contactos,
        };
    }

    // ── Cobros, cuotas, descuentos y memorándums ─────────────────────────────────────────────────

    /// <summary>
    /// Filtro de movimientos: un JOIN o un AND con sus parámetros. Se enlazan por tienda y número de contrato (la regla del
    /// sistema); para una tienda entera, solo por el código.
    /// </summary>
    private sealed record FiltroMovimientos(string Join, string Donde, Action<SqlParameterCollection> Parametros);

    private static FiltroMovimientos Pares(IReadOnlyList<(string Tienda, int Reg)> pares, string alias)
    {
        var valores = string.Join(", ", pares.Select((_, i) => $"(@t{i}, @r{i})"));
        return new FiltroMovimientos(
            $"JOIN (VALUES {valores}) v(Tienda, Reg) ON v.Tienda = LTRIM(RTRIM(ISNULL({alias}.{(alias == "d" ? "Tienda" : "Codigo")}, ''))) AND v.Reg = {alias}.Reg",
            string.Empty,
            ps =>
            {
                for (var i = 0; i < pares.Count; i++)
                {
                    ps.AddWithValue($"@t{i}", pares[i].Tienda);
                    ps.AddWithValue($"@r{i}", pares[i].Reg);
                }
            });
    }

    private static FiltroMovimientos PorTienda(string tienda, string alias) =>
        new(string.Empty,
            $"AND LTRIM(RTRIM(ISNULL({alias}.{(alias == "d" ? "Tienda" : "Codigo")}, ''))) = @Tienda",
            ps => ps.AddWithValue("@Tienda", tienda.Trim()));

    private async Task<IReadOnlyList<HistorialRecibo>> LeerRecibosAsync(
        SqlConnection conn, int empresaId, FiltroMovimientos filtro, CancellationToken ct)
    {
        // Los importes de ingreso salen de la regla única (SqlMontos): la misma de la Caja y de los reportes.
        await using var cmd = new SqlCommand($"""
            SELECT TOP (@Maximo)
                   m.MovimientoId,
                   ISNULL(m.Fecha, CAST(m.FechaCreacion AS date))                  AS Fecha,
                   ISNULL(NULLIF(LTRIM(RTRIM(m.Recibo)), ''), '')                  AS Numero,
                   LTRIM(RTRIM(ISNULL(m.Codigo, '')))                              AS Tienda,
                   m.Reg,
                   UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, ''))))                        AS Grupo,
                   ISNULL(LTRIM(RTRIM(m.Concepto)), '')                            AS Concepto,
                   CAST({SqlMontos.ReciboEnSuMoneda("m")} AS decimal(18,2))        AS Monto,
                   m.Moneda,
                   CAST({SqlMontos.IngresoSoles("m")} AS decimal(18,2))            AS IngresoSoles,
                   CAST({SqlMontos.IngresoDolares("m")} AS decimal(18,2))          AS IngresoDolares,
                   CAST({SqlMontos.ReciboAnulado("m")} AS bit)                     AS Anulado,
                   m.FechaAnu,
                   NULLIF(LTRIM(RTRIM(m.Usuario)), '')                             AS Cajero,
                   NULLIF(LTRIM(RTRIM(m.Afiliado)), '')                            AS Cliente,
                   NULLIF(LTRIM(RTRIM(m.Obs)), '')                                 AS Obs,
                   an.FechaRegistro                                                AS AnuladoEl,
                   an.Usuario                                                      AS AnuladoPor,
                   an.Motivo                                                       AS MotivoAnulacion
            FROM dbo.Movimiento m
            {filtro.Join}
            -- Quién, cuándo y por qué se anuló (migración 039); los anulados de antes del registro no lo tienen.
            OUTER APPLY (
                SELECT TOP 1 x.FechaRegistro, x.Usuario, x.Motivo
                FROM dbo.ReciboAnulacion x
                WHERE x.EmpresaId = m.EmpresaId AND x.MovimientoId = m.MovimientoId
                ORDER BY x.ReciboAnulacionId DESC
            ) an
            WHERE m.EmpresaId = @EmpresaId AND m.Op = 'I' AND m.Serie IS NOT NULL {filtro.Donde}
            ORDER BY ISNULL(m.Fecha, CAST(m.FechaCreacion AS date)) DESC, m.MovimientoId DESC;
            """, conn) { CommandTimeout = 60 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Maximo", MaximoMovimientos);
        filtro.Parametros(cmd.Parameters);

        var lista = new List<HistorialRecibo>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            lista.Add(new HistorialRecibo(
                MovimientoId: Convert.ToInt32(r.GetValue(0)),
                Fecha: Fecha(r, 1) ?? DateTime.MinValue,
                Numero: r.GetString(2),
                Tienda: r.GetString(3),
                Reg: Entero(r, 4),
                Grupo: r.GetString(5),
                Concepto: r.GetString(6),
                Monto: r.GetDecimal(7),
                Moneda: Monedas.Normalizar(Texto(r, 8)),
                IngresoSoles: r.GetDecimal(9),
                IngresoDolares: r.GetDecimal(10),
                Anulado: r.GetBoolean(11),
                FechaAnulacion: Fecha(r, 12),
                Cajero: Texto(r, 13),
                Cliente: Texto(r, 14),
                Observacion: Texto(r, 15),
                AnuladoEl: Fecha(r, 16),
                AnuladoPor: Texto(r, 17),
                MotivoAnulacion: Texto(r, 18)));
        }

        return lista;
    }

    private async Task<IReadOnlyList<HistorialCuota>> LeerCuotasAsync(
        SqlConnection conn, int empresaId, FiltroMovimientos filtro, CancellationToken ct)
    {
        // Una cuota es un movimiento sin serie con mes. Está cancelada con Estado = 1 o con recibo; lo cobrado a cuenta sale de
        // PagoCuota y lo rebajado, de DescuentoCuota (las mismas lecturas de Cobranza y Deudores).
        await using var cmd = new SqlCommand($"""
            SELECT TOP (@Maximo)
                   m.MovimientoId,
                   LTRIM(RTRIM(ISNULL(m.Codigo, '')))                              AS Tienda,
                   m.Reg,
                   UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, ''))))                        AS Grupo,
                   ISNULL(LTRIM(RTRIM(m.Concepto)), '')                            AS Concepto,
                   TRY_CAST(m.Mes AS int)                                          AS Mes,
                   m.Anno,
                   CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(m.Grupo, '')))) = 'ALQUILER'
                        THEN ISNULL(m.FFinal, ISNULL(m.FechaVen1, m.Fecha))
                        ELSE ISNULL(m.FechaVen1, m.Fecha) END                      AS Vence,
                   CAST({SqlMontos.Cuota("m")} AS decimal(18,2))                   AS Importe,
                   CAST(ISNULL(pc.Pagado, 0) AS decimal(18,2))                     AS Pagado,
                   CAST(ISNULL(dc.Descontado, 0) AS decimal(18,2))                 AS Descontado,
                   m.Moneda,
                   CAST(CASE WHEN ISNULL(m.Estado, 0) = 1
                              OR NULLIF(LTRIM(RTRIM(ISNULL(m.Recibo, ''))), '') IS NOT NULL
                             THEN 1 ELSE 0 END AS bit)                             AS Cancelada,
                   NULLIF(LTRIM(RTRIM(ISNULL(m.Recibo, ''))), '')                  AS Recibo,
                   CAST(CASE WHEN {SqlVencimiento.CuotaVencida("m")} THEN 1 ELSE 0 END AS bit) AS Vencida
            FROM dbo.Movimiento m
            {filtro.Join}
            OUTER APPLY (
                SELECT SUM(x.Monto) AS Pagado FROM dbo.PagoCuota x
                WHERE x.EmpresaId = m.EmpresaId AND x.CuotaId = m.MovimientoId AND x.Anulado = 0
            ) pc
            OUTER APPLY (
                SELECT SUM(d.Descuento) AS Descontado FROM dbo.DescuentoCuota d
                WHERE d.EmpresaId = m.EmpresaId AND d.CuotaId = m.MovimientoId AND d.Anulado = 0
            ) dc
            WHERE m.EmpresaId = @EmpresaId AND m.Op = 'I' AND m.Serie IS NULL AND m.Mes IS NOT NULL AND m.FechaAnu IS NULL
              {filtro.Donde}
            ORDER BY m.Anno DESC, TRY_CAST(m.Mes AS int) DESC, m.MovimientoId DESC;
            """, conn) { CommandTimeout = 60 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        cmd.Parameters.AddWithValue("@Maximo", MaximoMovimientos);
        filtro.Parametros(cmd.Parameters);

        var lista = new List<HistorialCuota>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            lista.Add(new HistorialCuota(
                CuotaId: Convert.ToInt32(r.GetValue(0)),
                Tienda: r.GetString(1),
                Reg: Entero(r, 2),
                Grupo: r.GetString(3),
                Concepto: r.GetString(4),
                Mes: Entero(r, 5),
                Anno: Entero(r, 6),
                Vence: Fecha(r, 7),
                Importe: r.GetDecimal(8),
                Pagado: r.GetDecimal(9),
                Descontado: r.GetDecimal(10),
                Moneda: Monedas.Normalizar(Texto(r, 11)),
                Cancelada: r.GetBoolean(12),
                Recibo: Texto(r, 13),
                Vencida: r.GetBoolean(14)));
        }

        return lista;
    }

    private async Task<IReadOnlyList<HistorialDescuento>> LeerDescuentosAsync(
        SqlConnection conn, int empresaId, FiltroMovimientos filtro, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT d.DescuentoId, LTRIM(RTRIM(ISNULL(d.Tienda, ''))), d.Reg, NULLIF(LTRIM(RTRIM(d.Inquilino)), ''), d.FechaInicio,
                   ISNULL(d.DescuentoMant, 0), ISNULL(d.DescuentoArb, 0), ISNULL(d.DescuentoMant, 0) + ISNULL(d.DescuentoArb, 0),
                   d.Activo, d.Aplicado, d.Mes, d.Anno, d.FechaAplicacion, NULLIF(LTRIM(RTRIM(d.Usuario)), '')
            FROM dbo.Descuento d
            {filtro.Join}
            WHERE d.EmpresaId = @EmpresaId {filtro.Donde}
            ORDER BY d.FechaInicio DESC, d.DescuentoId DESC;
            """, conn) { CommandTimeout = 60 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        filtro.Parametros(cmd.Parameters);

        var lista = new List<HistorialDescuento>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            lista.Add(new HistorialDescuento(
                DescuentoId: Convert.ToInt32(r.GetValue(0)),
                Tienda: r.GetString(1),
                Reg: Entero(r, 2),
                Inquilino: Texto(r, 3),
                FechaInicio: Fecha(r, 4),
                DescuentoMantenimiento: r.GetDecimal(5),
                DescuentoArbitrios: r.GetDecimal(6),
                Total: r.GetDecimal(7),
                Vigente: r.GetBoolean(8),
                Aplicado: r.GetBoolean(9),
                Mes: Entero(r, 10),
                Anno: Entero(r, 11),
                FechaAplicacion: Fecha(r, 12),
                Usuario: Texto(r, 13)));
        }

        return lista;
    }

    private Task<IReadOnlyList<HistorialMemorandum>> LeerMemorandumsPorClaveAsync(
        SqlConnection conn, int empresaId, IReadOnlyList<string> claves, CancellationToken ct)
    {
        if (claves.Count == 0) return Task.FromResult<IReadOnlyList<HistorialMemorandum>>([]);

        var nombres = claves.Select((_, i) => $"@k{i}").ToList();
        return LeerMemorandumsAsync(
            conn, empresaId, $"c.Clave IN ({string.Join(", ", nombres)})",
            ps =>
            {
                for (var i = 0; i < claves.Count; i++) ps.AddWithValue(nombres[i], claves[i]);
            },
            ct);
    }

    private Task<IReadOnlyList<HistorialMemorandum>> LeerMemorandumsPorTiendaAsync(
        SqlConnection conn, int empresaId, string tienda, CancellationToken ct) =>
        // Las cartas guardan sus tiendas en un texto «A-101, A-102»: se busca la tienda entera entre comas.
        LeerMemorandumsAsync(
            conn, empresaId,
            @"',' + REPLACE(ISNULL(c.Tiendas, ''), ' ', '') + ',' LIKE @Patron ESCAPE '\'",
            ps => ps.AddWithValue("@Patron", "%," + EscaparLike(tienda.Replace(" ", string.Empty)) + ",%"),
            ct);

    private static async Task<IReadOnlyList<HistorialMemorandum>> LeerMemorandumsAsync(
        SqlConnection conn, int empresaId, string condicion, Action<SqlParameterCollection> parametros, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT e.MemorandumEmisionId, e.Numero, e.Tipo, e.Fecha, e.Periodo, c.Tiendas, c.TotalSoles, c.TotalDolares
            FROM dbo.MemorandumCarta c
            JOIN dbo.MemorandumEmision e ON e.MemorandumEmisionId = c.MemorandumEmisionId
            WHERE c.EmpresaId = @EmpresaId AND {condicion}
            ORDER BY e.Fecha DESC, e.MemorandumEmisionId DESC;
            """, conn) { CommandTimeout = 60 };
        cmd.Parameters.AddWithValue("@EmpresaId", empresaId);
        parametros(cmd.Parameters);

        var lista = new List<HistorialMemorandum>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            lista.Add(new HistorialMemorandum(
                Convert.ToInt32(r.GetValue(0)), r.GetString(1), r.GetString(2), r.GetDateTime(3),
                Texto(r, 4), Texto(r, 5), r.GetDecimal(6), r.GetDecimal(7)));
        }

        return lista;
    }

    /// <summary>Un texto para un LIKE con ESCAPE '\': los signos que el LIKE entiende van como son.</summary>
    private static string EscaparLike(string texto) =>
        texto.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_").Replace("[", @"\[");

    // ── Lectura de columnas ──────────────────────────────────────────────────────────────────────

    private static string? Texto(SqlDataReader r, int i)
    {
        if (r.IsDBNull(i)) return null;
        var texto = Convert.ToString(r.GetValue(i))?.Trim();
        return string.IsNullOrEmpty(texto) ? null : texto;
    }

    private static int? Entero(SqlDataReader r, int i) => r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i));

    private static DateTime? Fecha(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDateTime(i);
}
