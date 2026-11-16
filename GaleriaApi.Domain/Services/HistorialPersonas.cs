using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Services;

/// <summary>
/// Una fila que habla de una persona: su ficha de inquilino o uno de sus contratos del padrón. <paramref name="Estado"/>
/// solo lo llevan los contratos (ver <see cref="HistorialPersonas.EstadoDe"/>).
/// </summary>
public sealed record NodoPersona(
    bool EsFicha,
    int Id,
    int? InquilinoId,
    string Nombre,
    string? Dni,
    string? Ruc,
    string? Ce,
    string? Representante,
    DateTime? Inicio,
    DateTime? Fin,
    string? Puesto,
    string? Estado);

/// <summary>Todo lo que el sistema sabe de una misma persona: su ficha (o fichas repetidas) y sus contratos.</summary>
public sealed class GrupoPersona
{
    public required IReadOnlyList<NodoPersona> Nodos { get; init; }
    public required string Clave { get; init; }
    public required string Nombre { get; init; }
    public int? InquilinoId { get; init; }
    public string? Dni { get; init; }
    public string? Ruc { get; init; }
    public string? Ce { get; init; }
    public required IReadOnlyCollection<string> Tokens { get; init; }

    public IEnumerable<NodoPersona> Contratos => Nodos.Where(n => !n.EsFicha);
}

/// <summary>Las personas reconocidas entre todas las fichas y contratos, con la forma de encontrarlas por su clave.</summary>
public sealed class AgrupacionPersonas
{
    private readonly Dictionary<string, GrupoPersona> _porToken;
    private readonly Dictionary<int, GrupoPersona> _porContrato;

    internal AgrupacionPersonas(
        IReadOnlyList<GrupoPersona> grupos, Dictionary<string, GrupoPersona> porToken, Dictionary<int, GrupoPersona> porContrato)
    {
        Grupos = grupos;
        _porToken = porToken;
        _porContrato = porContrato;
    }

    public IReadOnlyList<GrupoPersona> Grupos { get; }

    public GrupoPersona? Encontrar(ClavePersona clave) => _porToken.GetValueOrDefault(clave.Token);

    /// <summary>La clave de la persona dueña de un contrato del padrón, para enlazar desde la ficha de la tienda.</summary>
    public string? ClaveDeContrato(int padronId) => _porContrato.GetValueOrDefault(padronId)?.Clave;
}

/// <summary>
/// Reglas del historial que no dependen de la base: quién es la misma persona (por su ficha, su DNI/CE o su RUC; por el
/// nombre solo si no hay nada más), cómo se busca, en qué estado está un contrato y las sumas de la ficha.
/// </summary>
public static class HistorialPersonas
{
    // ── Quién es quién ───────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Junta las filas que son de la misma persona: las que comparten ficha de inquilino, documento (DNI o carné de
    /// extranjería) o RUC. El nombre solo une las filas que no traen ninguno de esos datos: dos «Juan Pérez» con distinto
    /// DNI son dos personas.
    /// </summary>
    public static AgrupacionPersonas Agrupar(IReadOnlyList<NodoPersona> nodos)
    {
        var tokens = nodos.Select(TokensDe).ToList();
        var padre = Enumerable.Range(0, nodos.Count).ToArray();

        int Raiz(int x)
        {
            while (padre[x] != x)
            {
                padre[x] = padre[padre[x]];
                x = padre[x];
            }

            return x;
        }

        var primero = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < nodos.Count; i++)
        {
            foreach (var token in tokens[i])
            {
                if (primero.TryGetValue(token, out var j))
                {
                    var (a, b) = (Raiz(i), Raiz(j));
                    if (a != b) padre[Math.Max(a, b)] = Math.Min(a, b);
                }
                else
                {
                    primero[token] = i;
                }
            }
        }

        var grupos = new List<GrupoPersona>();
        var porToken = new Dictionary<string, GrupoPersona>(StringComparer.Ordinal);
        var porContrato = new Dictionary<int, GrupoPersona>();

        foreach (var miembros in Enumerable.Range(0, nodos.Count)
                     .Where(i => tokens[i].Count > 0)
                     .GroupBy(Raiz))
        {
            var indices = miembros.ToList();
            var grupo = ArmarGrupo(indices.Select(i => nodos[i]).ToList(), indices.SelectMany(i => tokens[i]).ToHashSet());
            grupos.Add(grupo);

            foreach (var token in grupo.Tokens) porToken[token] = grupo;
            foreach (var contrato in grupo.Contratos) porContrato[contrato.Id] = grupo;
        }

        grupos.Sort((a, b) =>
        {
            var porNombre = string.CompareOrdinal(CuadroMantenimiento.Normalizar(a.Nombre), CuadroMantenimiento.Normalizar(b.Nombre));
            return porNombre != 0 ? porNombre : string.CompareOrdinal(a.Clave, b.Clave);
        });

        return new AgrupacionPersonas(grupos, porToken, porContrato);
    }

    private static List<string> TokensDe(NodoPersona nodo)
    {
        var tokens = new List<string>(4);
        if (nodo.InquilinoId is > 0) tokens.Add($"I:{nodo.InquilinoId}");

        foreach (var documento in new[] { nodo.Dni, nodo.Ce })
        {
            if (ClaveHistorial.DocumentoUtil(documento) is { } util) tokens.Add($"D:{util}");
        }

        if (ClaveHistorial.DocumentoUtil(nodo.Ruc) is { } ruc) tokens.Add($"R:{ruc}");

        if (tokens.Count == 0)
        {
            var nombre = CuadroMantenimiento.Normalizar(nodo.Nombre);
            if (nombre.Length > 0) tokens.Add($"N:{nombre}");
        }

        return tokens.Distinct(StringComparer.Ordinal).ToList();
    }

    private static GrupoPersona ArmarGrupo(IReadOnlyList<NodoPersona> miembros, HashSet<string> tokens)
    {
        // Primero su ficha (la más antigua, si hay varias repetidas); si no tiene, su contrato más reciente.
        var ordenados = miembros
            .OrderBy(n => n.EsFicha ? 0 : 1)
            .ThenBy(n => n.EsFicha ? n.Id : 0)
            .ThenByDescending(n => n.Inicio ?? DateTime.MinValue)
            .ThenByDescending(n => n.Id)
            .ToList();
        var principal = ordenados[0];

        string? Primero(Func<NodoPersona, string?> campo) =>
            ordenados.Select(n => ClaveHistorial.DocumentoUtil(campo(n))).FirstOrDefault(d => d is not null);

        var dni = Primero(n => n.Dni);
        var ce = Primero(n => n.Ce);
        var ruc = Primero(n => n.Ruc);
        var inquilinoId = ordenados.Select(n => n.InquilinoId).FirstOrDefault(id => id is > 0);

        return new GrupoPersona
        {
            Nodos = ordenados,
            Nombre = principal.Nombre,
            InquilinoId = inquilinoId,
            Dni = dni,
            Ruc = ruc,
            Ce = ce,
            // El carné de extranjería hace de documento cuando no hay DNI: su marca es la misma «D:».
            Clave = MemorandumCartas.ClaveInquilino(inquilinoId, dni ?? ce, ruc, principal.Nombre),
            Tokens = tokens,
        };
    }

    // ── Búsqueda ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Las personas que coinciden con lo escrito (nombre, representante, DNI, carné o RUC; sin importar mayúsculas ni
    /// tildes): primero el documento exacto, luego los nombres que empiezan igual, luego los que lo contienen.
    /// </summary>
    public static IReadOnlyList<GrupoPersona> Buscar(AgrupacionPersonas agrupacion, string? texto, int maximo)
    {
        var q = CuadroMantenimiento.Normalizar(texto);
        if (q.Length < 2 || maximo <= 0) return [];

        var palabras = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var documento = q.Replace(" ", string.Empty);

        bool Coincide(string normalizado) =>
            normalizado.Contains(q, StringComparison.Ordinal)
            || (palabras.Length > 1 && palabras.All(p => normalizado.Contains(p, StringComparison.Ordinal)));

        int? Puntaje(GrupoPersona grupo)
        {
            int? mejor = null;

            void Probar(int puntos)
            {
                if (mejor is null || puntos < mejor) mejor = puntos;
            }

            foreach (var nodo in grupo.Nodos)
            {
                var nombre = CuadroMantenimiento.Normalizar(nodo.Nombre);
                if (nombre == q) Probar(0);
                else if (nombre.StartsWith(q, StringComparison.Ordinal)) Probar(1);
                else if (nombre.Contains(q, StringComparison.Ordinal)) Probar(2);
                else if (Coincide(nombre)) Probar(3);

                var representante = CuadroMantenimiento.Normalizar(nodo.Representante);
                if (representante.Length > 0 && Coincide(representante)) Probar(4);
            }

            foreach (var token in grupo.Tokens)
            {
                if (token.Length < 3 || token[0] is not ('D' or 'R')) continue;

                var valor = token[2..];
                if (valor == documento) Probar(0);
                else if (valor.StartsWith(documento, StringComparison.Ordinal)) Probar(1);
                else if (valor.Contains(documento, StringComparison.Ordinal)) Probar(3);
            }

            return mejor;
        }

        return agrupacion.Grupos
            .Select(g => (Grupo: g, Puntos: Puntaje(g)))
            .Where(x => x.Puntos is not null)
            .OrderBy(x => x.Puntos)
            .ThenBy(x => CuadroMantenimiento.Normalizar(x.Grupo.Nombre), StringComparer.Ordinal)
            .Take(maximo)
            .Select(x => x.Grupo)
            .ToList();
    }

    public static HistorialPersonaResumen Resumen(GrupoPersona grupo)
    {
        var contratos = grupo.Contratos.ToList();
        var tiendas = contratos
            .Select(c => c.Puesto?.Trim())
            .Where(t => !string.IsNullOrEmpty(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(t => t, StringComparer.OrdinalIgnoreCase)
            .ToList();
        const int Mostradas = 6;

        return new HistorialPersonaResumen(
            grupo.Clave,
            grupo.Nombre,
            grupo.Dni ?? grupo.Ce ?? grupo.Ruc,
            contratos.Count,
            contratos.Count(c => c.Estado is "ACTUAL" or "FUTURO"),
            string.Join(", ", tiendas.Take(Mostradas)) + (tiendas.Count > Mostradas ? $" y {tiendas.Count - Mostradas} más" : string.Empty));
    }

    // ── Contratos y tiendas ──────────────────────────────────────────────────────────────────────

    /// <summary>
    /// El estado de un contrato como se le dice en pantalla. Un contrato borrado antes de que existiera la anulación con
    /// registro queda «DADO DE BAJA»; uno anulado después, «ANULADO».
    /// </summary>
    public static string EstadoDe(string? situacion, string? estadoContrato, bool borrado, string? activo)
    {
        var sit = Mayusculas(situacion);
        var est = Mayusculas(estadoContrato);

        if (sit == "ANULADO" || est == "ANULADO") return "ANULADO";
        if (borrado) return "DADO DE BAJA";
        if (sit == "FUTURO") return "FUTURO";
        if (est == "VENCIDO" || sit == "VENCIDO") return "VENCIDO";
        if (Mayusculas(activo) == "N") return "INACTIVO";
        if (sit == "ACTUAL" || est == "ACTIVO") return "ACTUAL";
        return sit.Length > 0 ? sit : "SIN ESTADO";
    }

    /// <summary>
    /// Cómo está la tienda hoy y quién la tiene: el contrato actual, si no el futuro, si no el vencido; y entre varios del
    /// mismo estado, el que termina más tarde (la misma regla de la lista de Tiendas, para no decir otra cosa).
    /// </summary>
    public static (string Situacion, NodoPersona? Ocupante) SituacionDeTienda(IEnumerable<NodoPersona> contratos)
    {
        var lista = contratos.Where(c => !c.EsFicha).ToList();
        foreach (var estado in new[] { "ACTUAL", "FUTURO", "VENCIDO" })
        {
            var contrato = lista
                .Where(c => c.Estado == estado)
                .OrderByDescending(c => c.Fin ?? DateTime.MinValue)
                .ThenByDescending(c => c.Id)
                .FirstOrDefault();
            if (contrato is not null) return (estado, contrato);
        }

        return ("LIBRE", null);
    }

    // ── Sumas de la ficha ────────────────────────────────────────────────────────────────────────

    public static HistorialResumen Resumir(
        IReadOnlyList<HistorialContrato> contratos, IReadOnlyList<HistorialRecibo> recibos, IReadOnlyList<HistorialCuota> cuotas)
    {
        var validos = recibos.Where(r => !r.Anulado).ToList();
        var pendientes = cuotas.Where(c => c.Saldo > 0m).ToList();
        var vencidas = pendientes.Where(c => c.Vencida).ToList();

        // Un contrato dado de baja o anulado ya no cobra: lo que sigue pendiente a su nombre, o a nombre de un contrato que
        // no está, es lo que quedó huérfano.
        var vivos = contratos
            .Where(c => c.Estado is not ("DADO DE BAJA" or "ANULADO"))
            .Select(c => Llave(c.Tienda, c.Reg))
            .Where(l => l is not null)
            .ToHashSet();
        var conocidos = contratos.Select(c => Llave(c.Tienda, c.Reg)).Where(l => l is not null).ToHashSet();

        return new HistorialResumen
        {
            CuotasHuerfanas = pendientes.Count(c => Llave(c.Tienda, c.Reg) is not { } l || !vivos.Contains(l)),
            RecibosSinContrato = recibos.Count(r => Llave(r.Tienda, r.Reg) is not { } l || !conocidos.Contains(l)),
            Contratos = contratos.Count,
            Vigentes = contratos.Count(c => c.Estado is "ACTUAL" or "FUTURO"),
            Anulados = contratos.Count(c => c.Estado == "ANULADO"),
            Recibos = validos.Count,
            RecibosAnulados = recibos.Count - validos.Count,
            CobradoSoles = validos.Sum(r => r.IngresoSoles),
            CobradoDolares = validos.Sum(r => r.IngresoDolares),
            CuotasPendientes = pendientes.Count,
            PendienteSoles = SaldoEn(pendientes, dolares: false),
            PendienteDolares = SaldoEn(pendientes, dolares: true),
            VencidoSoles = SaldoEn(vencidas, dolares: false),
            VencidoDolares = SaldoEn(vencidas, dolares: true),
        };
    }

    /// <summary>Lo cobrado en cada año: los recibos vigentes, con lo que entró a la caja en cada moneda.</summary>
    public static IReadOnlyList<HistorialAnual> CobradoPorAnno(IEnumerable<HistorialRecibo> recibos) =>
        recibos
            .Where(r => !r.Anulado)
            .GroupBy(r => r.Fecha.Year)
            .Select(g => new HistorialAnual(g.Key, g.Count(), g.Sum(r => r.IngresoSoles), g.Sum(r => r.IngresoDolares)))
            .OrderByDescending(a => a.Anno)
            .ToList();

    /// <summary>
    /// A cada contrato, lo que cobró y lo que debe: sus recibos y cuotas, que se enlazan por tienda y número de contrato.
    /// Un contrato sin número no se puede enlazar.
    /// </summary>
    public static IReadOnlyList<HistorialContrato> ConMovimientos(
        IReadOnlyList<HistorialContrato> contratos, IReadOnlyList<HistorialRecibo> recibos, IReadOnlyList<HistorialCuota> cuotas)
    {
        var cobrado = recibos
            .Where(r => !r.Anulado && Llave(r.Tienda, r.Reg) is not null)
            .GroupBy(r => Llave(r.Tienda, r.Reg)!)
            .ToDictionary(g => g.Key, g => (Soles: g.Sum(r => r.IngresoSoles), Dolares: g.Sum(r => r.IngresoDolares)));

        var pendiente = cuotas
            .Where(c => c.Saldo > 0m && Llave(c.Tienda, c.Reg) is not null)
            .GroupBy(c => Llave(c.Tienda, c.Reg)!)
            .ToDictionary(g => g.Key, g => (Soles: SaldoEn(g, dolares: false), Dolares: SaldoEn(g, dolares: true)));

        return contratos
            .Select(c =>
            {
                var llave = Llave(c.Tienda, c.Reg);
                if (llave is null) return c;

                var (cobSoles, cobDolares) = cobrado.GetValueOrDefault(llave);
                var (penSoles, penDolares) = pendiente.GetValueOrDefault(llave);
                return c with
                {
                    CobradoSoles = cobSoles,
                    CobradoDolares = cobDolares,
                    PendienteSoles = penSoles,
                    PendienteDolares = penDolares,
                };
            })
            .ToList();
    }

    /// <summary>Con qué se enlazan los movimientos a su contrato: la tienda y el número del contrato.</summary>
    private static string? Llave(string tienda, int? reg) => reg is null ? null : $"{tienda.Trim().ToUpperInvariant()}|{reg}";

    private static decimal SaldoEn(IEnumerable<HistorialCuota> cuotas, bool dolares) =>
        cuotas.Where(c => Monedas.EsDolares(c.Moneda) == dolares).Sum(c => c.Saldo);

    private static string Mayusculas(string? texto) => (texto ?? string.Empty).Trim().ToUpperInvariant();
}
