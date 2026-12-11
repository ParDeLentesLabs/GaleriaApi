using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Application.Services;

/// <summary>
/// Memorándums de deuda (FoxPro memora y memora_M). Las cartas salen de la Situación Actual
/// calculada (alquiler) o del cuadro de Recibos de Mantenimiento del mes (mantenimiento), nunca de
/// cifras guardadas. La vista previa no gasta número; emitir reserva el número y guarda lo impreso.
/// </summary>
public sealed class MemorandumService : IMemorandumService
{
    public const string Alquiler = "ALQUILER";
    public const string Mantenimiento = "MANTENIMIENTO";

    private const decimal Tolerancia = DistribucionPagoCuotas.Tolerancia;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IMemorandumRepository _memorandumRepository;
    private readonly IEmpresaRepository _empresaRepository;
    private readonly ISituacionActualRepository _situacionRepository;
    private readonly IRecibosMantenimientoRepository _recibosRepository;
    private readonly ICobranzaRepository _cobranzaRepository;

    public MemorandumService(
        IMemorandumRepository memorandumRepository,
        IEmpresaRepository empresaRepository,
        ISituacionActualRepository situacionRepository,
        IRecibosMantenimientoRepository recibosRepository,
        ICobranzaRepository cobranzaRepository)
    {
        _memorandumRepository = memorandumRepository;
        _empresaRepository = empresaRepository;
        _situacionRepository = situacionRepository;
        _recibosRepository = recibosRepository;
        _cobranzaRepository = cobranzaRepository;
    }

    public async Task<(int Numero, string Texto)> ObtenerSiguienteNumeroAsync(
        int usuarioId, int empresaId, int anio, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var numero = await _memorandumRepository.ObtenerSiguienteNumeroAsync(empresaId, anio, cancellationToken);
        return (numero, FormatoNumero(numero, anio));
    }

    public async Task<MemorandumDocumentoDto> ObtenerPreviewAsync(
        int usuarioId, int empresaId, MemorandumPreviewRequestDto request, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var numero = string.IsNullOrWhiteSpace(request.NumeroMemorandum) ? "S/N" : request.NumeroMemorandum.Trim();
        return await ArmarAsync(empresaId, request, numero, cancellationToken);
    }

    public async Task<MemorandumDocumentoDto> EmitirAsync(
        int usuarioId, int empresaId, string? usuario, MemorandumPreviewRequestDto request, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        // Emitir reserva el correlativo del año: un pedido vacío emitía con el criterio por omisión (R3 de 1 a 999) y
        // gastaba un número (B-09 del CODIGO 123). La pantalla siempre manda el tipo.
        var tipoPedido = request.Tipo?.Trim();
        if (!string.Equals(tipoPedido, Alquiler, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(tipoPedido, Mantenimiento, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Indique qué memorándum se emite ({Alquiler} o {Mantenimiento}) con sus criterios.");

        var fecha = ParseFecha(request.Fecha) ?? HoraPeru.Hoy();
        var numero = string.IsNullOrWhiteSpace(request.NumeroMemorandum) ? null : request.NumeroMemorandum.Trim();
        int? correlativo = null;
        if (numero is null)
        {
            correlativo = await _memorandumRepository.ObtenerSiguienteNumeroAsync(empresaId, fecha.Year, cancellationToken);
            numero = FormatoNumero(correlativo.Value, fecha.Year);
        }
        else
        {
            // «015-2026» o «15»: el correlativo del año sube hasta ese número.
            var m = Regex.Match(numero, @"^0*(\d{1,6})\b");
            if (m.Success && int.TryParse(m.Groups[1].Value, out var n) && n > 0)
            {
                correlativo = n;
            }
        }

        var documento = await ArmarAsync(empresaId, request, numero, cancellationToken);
        if (documento.Cartas.Count == 0)
        {
            throw new InvalidOperationException("No hay cartas que emitir con esos criterios.");
        }

        var emision = new MemorandumEmision
        {
            EmpresaId = empresaId,
            Tipo = documento.Tipo,
            Anio = documento.Anio,
            Numero = documento.Numero,
            Fecha = documento.Fecha,
            Periodo = documento.Periodo,
            Criterio = documento.Criterio,
            Nota = request.Nota,
            Cartas = documento.Cartas.Count,
            TotalSoles = documento.TotalSoles,
            TotalDolares = documento.TotalDolares,
            Contenido = JsonSerializer.Serialize(documento, Json),
            Usuario = usuario,
            Destinatarios = documento.Cartas.Select(c => new MemorandumCartaEmitida
            {
                Clave = c.Clave,
                Nombre = c.Nombre,
                Tiendas = c.Tiendas,
                Regs = string.Join(", ", c.Lineas.Select(l => l.Reg).Distinct()),
                TotalSoles = c.TotalSoles,
                TotalDolares = c.TotalDolares,
            }).ToList(),
        };

        var id = await _memorandumRepository.EmitirAsync(emision, correlativo, cancellationToken);
        return ConRegistro(documento, id, HoraPeru.Ahora(), usuario);
    }

    public async Task<IReadOnlyList<MemorandumEmisionResumenDto>> ListarEmisionesAsync(
        int usuarioId, int empresaId, int? anio, string? tipo, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var emisiones = await _memorandumRepository.ListarEmisionesAsync(empresaId, anio, tipo, cancellationToken);
        return emisiones.Select(e => new MemorandumEmisionResumenDto
        {
            Id = e.MemorandumEmisionId,
            Tipo = e.Tipo,
            Anio = e.Anio,
            Numero = e.Numero,
            Fecha = e.Fecha,
            Periodo = e.Periodo,
            Criterio = e.Criterio,
            Cartas = e.Cartas,
            TotalSoles = e.TotalSoles,
            TotalDolares = e.TotalDolares,
            Usuario = e.Usuario,
            FechaEmision = e.FechaRegistro + HoraPeru.Desfase,
        }).ToList();
    }

    public async Task<MemorandumDocumentoDto?> ObtenerEmisionAsync(
        int usuarioId, int empresaId, int id, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var emision = await _memorandumRepository.ObtenerEmisionAsync(empresaId, id, cancellationToken);
        if (emision is null)
        {
            return null;
        }

        var documento = JsonSerializer.Deserialize<MemorandumDocumentoDto>(emision.Contenido, Json)
            ?? throw new InvalidOperationException("El memorándum guardado no se pudo leer.");
        return ConRegistro(documento, emision.MemorandumEmisionId, emision.FechaRegistro + HoraPeru.Desfase, emision.Usuario);
    }

    public static string FormatoNumero(int numero, int anio) => $"{numero:D3}-{anio}";

    private async Task<MemorandumDocumentoDto> ArmarAsync(
        int empresaId, MemorandumPreviewRequestDto request, string numero, CancellationToken cancellationToken)
    {
        var tipo = string.Equals(request.Tipo?.Trim(), Mantenimiento, StringComparison.OrdinalIgnoreCase) ? Mantenimiento : Alquiler;
        var fecha = ParseFecha(request.Fecha) ?? HoraPeru.Hoy();
        var tienda = string.IsNullOrWhiteSpace(request.Tienda) ? null : request.Tienda.Trim();
        var elegidas = request.Cartas?.Where(c => !string.IsNullOrWhiteSpace(c)).ToHashSet(StringComparer.Ordinal);

        List<MemorandumCartaDto> cartas;
        string criterio;
        string? periodo = null;
        DateTime? lecturaHasta = null;

        if (tipo == Alquiler)
        {
            if (request.R3Hasta < request.R3Desde)
            {
                throw new ArgumentException("R3 hasta no puede ser menor que R3 desde.");
            }

            var situaciones = await _situacionRepository.ListarPorEmpresaAsync(empresaId, cancellationToken);
            if (tienda is not null)
            {
                situaciones = situaciones.Where(s => string.Equals(s.Tienda, tienda, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            var porContrato = situaciones
                .GroupBy(s => (s.Tienda.ToUpperInvariant(), s.Reg))
                .ToDictionary(g => g.Key, g => g.First());
            var contratos = situaciones.Select(s => new ContratoMemo(
                Clave: MemorandumCartas.ClaveInquilino(s.InquilinoId, s.Dni, s.Ruc, s.Nombre),
                Nombre: s.Nombre,
                Tienda: s.Tienda,
                Reg: s.Reg,
                Piso: s.Piso,
                FechaInicio: s.FechaInicio,
                FechaFin: s.FechaFin,
                Moneda: s.Moneda ?? Monedas.Soles,
                Total: s.TotalSoles + s.TotalDolares,
                ACuenta: s.ACuenta,
                Saldo: s.SaldoSoles + s.SaldoDolares,
                DeudaVencida: s.R3Soles + s.R3Dolares,
                R3: s.R3,
                Estado: s.Estado)).ToList();

            cartas = MemorandumCartas
                .Alquiler(contratos, request.R3Desde, request.R3Hasta, request.AgruparSaldosVencidos)
                .Where(c => elegidas is null || elegidas.Count == 0 || elegidas.Contains(c.Clave))
                .Select(c =>
                {
                    var primero = porContrato.GetValueOrDefault((c.Lineas[0].Tienda.ToUpperInvariant(), c.Lineas[0].Reg));
                    return new MemorandumCartaDto
                    {
                        CartaId = c.Clave,
                        Clave = c.Clave,
                        Nombre = c.Nombre,
                        Tiendas = string.Join(", ", c.Tiendas),
                        Piso = primero?.Piso,
                        Dni = primero?.Dni,
                        Ruc = primero?.Ruc,
                        RepresentanteLegal = primero?.RepresentanteLegal,
                        TotalSoles = Math.Round(c.TotalSoles, 2),
                        TotalDolares = Math.Round(c.TotalDolares, 2),
                        Lineas = c.Lineas.Select(l => new MemorandumLineaDto
                        {
                            Tienda = l.Tienda,
                            Reg = l.Reg,
                            Piso = l.Piso,
                            FechaInicio = l.FechaInicio,
                            FechaFin = l.FechaFin,
                            Moneda = Monedas.Normalizar(l.Moneda),
                            Total = l.Total,
                            ACuenta = l.ACuenta,
                            Saldo = l.Saldo,
                            DeudaVencida = l.DeudaVencida,
                            R3 = l.R3,
                        }).ToList(),
                    };
                })
                .ToList();

            criterio = $"R3 de {request.R3Desde.ToString("0.##", CultureInfo.InvariantCulture)} a {request.R3Hasta.ToString("0.##", CultureInfo.InvariantCulture)}"
                + (request.AgruparSaldosVencidos ? " · incluye y agrupa saldos de contratos vencidos" : string.Empty)
                + (tienda is null ? string.Empty : $" · tienda {tienda}");
        }
        else
        {
            var mes = request.Mes ?? fecha.Month;
            var anno = request.Anno ?? fecha.Year;
            if (mes is < 1 or > 12 || anno is < 2000 or > 2100)
            {
                throw new ArgumentException("Indique el mes y el año del mantenimiento.");
            }

            var cuadro = await _recibosRepository.ObtenerCuadroAsync(empresaId, mes, anno, cancellationToken);
            periodo = $"{RecibosMantenimientoService.Meses[mes - 1]} {anno}";
            lecturaHasta = cuadro.LecturaHasta;

            cartas = cuadro.Filas
                .Where(f => f.Calculo.PorCobrar > Tolerancia)
                .Where(f => !request.SoloConCargoMes || f.Calculo.TieneCargoMes)
                .Where(f => tienda is null || string.Equals(f.Tienda, tienda, StringComparison.OrdinalIgnoreCase))
                .Select(f =>
                {
                    var clave = MemorandumCartas.ClaveInquilino(f.InquilinoId, f.Dni, f.Ruc, f.Nombre);
                    return new MemorandumCartaDto
                    {
                        CartaId = $"{clave}|{f.Tienda}|{f.Reg}",
                        Clave = clave,
                        Nombre = f.Nombre,
                        Tiendas = f.Tienda,
                        Piso = f.Piso,
                        Dni = f.Dni,
                        Ruc = f.Ruc,
                        RepresentanteLegal = f.RepresentanteLegal,
                        TotalSoles = f.Calculo.PorCobrar,
                        Lineas =
                        [
                            new MemorandumLineaDto
                            {
                                Tienda = f.Tienda,
                                Reg = f.Reg,
                                Piso = f.Piso,
                                Moneda = Monedas.Soles,
                                Periodo = periodo,
                                LecturaHasta = f.Calculo.LecturaHasta ?? cuadro.LecturaHasta,
                                TotalMes = f.Calculo.TotalMes,
                                DeudaAnterior = f.Calculo.SaldoAnterior,
                                Total = f.Calculo.TotalDeuda,
                                ACuenta = f.Calculo.Cobrado + f.Calculo.Descuento,
                                Saldo = f.Calculo.PorCobrar,
                                DeudaVencida = f.Calculo.PorCobrar,
                            },
                        ],
                    };
                })
                .Where(c => elegidas is null || elegidas.Count == 0 || elegidas.Contains(c.CartaId))
                .ToList();

            criterio = periodo
                + (request.SoloConCargoMes ? " · contratos con cargo en el mes" : " · todos los contratos con deuda")
                + (tienda is null ? string.Empty : $" · tienda {tienda}");
        }

        // Qué memorándum recibió ya cada inquilino: si lo vencido no cambió desde entonces, lo
        // que corresponde es reimprimir aquella carta y no gastar un número nuevo.
        var previos = await _memorandumRepository.ObtenerUltimosPorClaveAsync(
            empresaId, tipo, cartas.Select(c => c.Clave).ToList(), cancellationToken);
        if (previos.Count > 0)
        {
            cartas = cartas.Select(c => previos.TryGetValue(c.Clave, out var previo)
                ? ConUltimoMemo(c, previo)
                : c).ToList();
        }

        if (request.IncluirEstadoCuenta)
        {
            var conEstados = new List<MemorandumCartaDto>(cartas.Count);
            foreach (var carta in cartas)
            {
                var estados = new List<EstadoCuentaMemoDto>();
                foreach (var linea in carta.Lineas)
                {
                    estados.Add(await EstadoCuentaAsync(empresaId, linea, tipo, cancellationToken));
                }
                conEstados.Add(ConEstadosCuenta(carta, estados));
            }
            cartas = conEstados;
        }

        return new MemorandumDocumentoDto
        {
            Tipo = tipo,
            Anio = fecha.Year,
            Numero = numero,
            Fecha = fecha,
            FechaTexto = FechaEnLetras(fecha),
            Periodo = periodo,
            LecturaHasta = lecturaHasta,
            Nota = request.Nota,
            IncluirNota = request.IncluirNota && !string.IsNullOrWhiteSpace(request.Nota),
            IncluirEstadoCuenta = request.IncluirEstadoCuenta,
            Criterio = criterio,
            Cartas = cartas,
            TotalSoles = cartas.Sum(c => c.TotalSoles),
            TotalDolares = cartas.Sum(c => c.TotalDolares),
        };
    }

    /// <summary>Cuántos estados de cuenta arma una impresión en lote como mucho.</summary>
    public const int TopeEstadosCuenta = 400;

    public async Task<IReadOnlyList<MemorandumCartaDto>> EstadosCuentaAsync(
        int usuarioId, int empresaId, string? grupo, string? tienda, int? reg, string? piso, bool soloConSaldo,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var tipo = string.Equals(grupo?.Trim(), "MANTENIMIENTO", StringComparison.OrdinalIgnoreCase) ? "MANTENIMIENTO" : "ALQUILER";
        tienda = string.IsNullOrWhiteSpace(tienda) ? null : tienda.Trim();
        piso = string.IsNullOrWhiteSpace(piso) ? null : piso.Trim();

        IEnumerable<SituacionActual> contratos = tienda is null
            ? (await _situacionRepository.ListarPorEmpresaAsync(empresaId, cancellationToken))
                // En lote, los contratos vigentes (como el estado de cuenta en lote de FoxPro, sobre el padrón actual).
                .Where(s => string.Equals(s.Situacion?.Trim(), "ACTUAL", StringComparison.OrdinalIgnoreCase))
            : await _situacionRepository.ListarPorTiendaAsync(empresaId, tienda, cancellationToken);

        if (tienda is not null) contratos = contratos.Where(s => string.Equals(s.Tienda?.Trim(), tienda, StringComparison.OrdinalIgnoreCase));
        if (reg is > 0) contratos = contratos.Where(s => s.Reg == reg);
        if (piso is not null) contratos = contratos.Where(s => string.Equals(s.Piso?.Trim(), piso, StringComparison.OrdinalIgnoreCase));

        var lista = contratos
            .GroupBy(s => (Tienda: s.Tienda.Trim(), s.Reg)).Select(g => g.First())
            .OrderBy(s => s.PisoOrden ?? int.MaxValue).ThenBy(s => s.Piso).ThenBy(s => s.Tienda).ThenBy(s => s.Reg)
            .ToList();
        if (lista.Count > TopeEstadosCuenta)
        {
            throw new ArgumentException(
                $"Son {lista.Count} contratos y se imprimen hasta {TopeEstadosCuenta} a la vez: elija un piso o marque «solo los que deben».");
        }

        var resultado = new List<MemorandumCartaDto>();
        foreach (var s in lista)
        {
            var esMant = tipo == "MANTENIMIENTO";
            var moneda = esMant ? Monedas.Soles : Monedas.Normalizar(s.Moneda);
            var linea = new MemorandumLineaDto
            {
                Tienda = s.Tienda.Trim(),
                Reg = s.Reg,
                Piso = s.Piso,
                Moneda = moneda,
                R3 = esMant ? 0m : s.R3,
                DeudaVencida = esMant ? 0m : (Monedas.EsDolares(moneda) ? s.R3Dolares : s.R3Soles),
            };
            var ec = await EstadoCuentaAsync(empresaId, linea, tipo, cancellationToken);
            if (soloConSaldo && ec.Saldo <= Tolerancia) continue;
            if (ec.Lineas.Count == 0 && tienda is null) continue;

            resultado.Add(new MemorandumCartaDto
            {
                CartaId = $"{s.Tienda.Trim()}|{s.Reg}",
                Clave = $"{s.Tienda.Trim()}|{s.Reg}",
                Nombre = s.Nombre,
                Tiendas = s.Tienda.Trim(),
                Piso = s.Piso,
                Dni = s.Dni,
                Ruc = s.Ruc,
                RepresentanteLegal = s.RepresentanteLegal,
                Lineas = [linea],
                EstadosCuenta = [ec],
            });
        }

        return resultado;
    }

    /// <summary>
    /// Estado de cuenta del contrato, como FoxPro (ctas.frx / ctas_mm.frx): todos sus cargos y todos
    /// sus pagos, con el saldo total. Los pagos no se pueden repartir por mes sin inventar, así que
    /// no se recorta por período.
    /// </summary>
    private async Task<EstadoCuentaMemoDto> EstadoCuentaAsync(
        int empresaId, MemorandumLineaDto linea, string grupo, CancellationToken cancellationToken)
    {
        var movimientos = await _cobranzaRepository.ObtenerEstadoCuentaAsync(empresaId, linea.Tienda, linea.Reg, grupo, cancellationToken);
        var lineas = movimientos
            .OrderBy(m => m.Op == "E" ? 0 : 1)
            .ThenBy(m => m.Fecha ?? DateTime.MaxValue)
            .Select(m => new EstadoCuentaLineaDto
            {
                Op = m.Op,
                Tienda = m.Tienda,
                Recibo = m.Recibo,
                Fecha = m.Fecha,
                Concepto = m.Concepto,
                Mes = m.Mes,
                Anno = m.Anno,
                Monto = m.Monto,
                Moneda = m.Moneda,
                Piso = m.Piso,
                FInicio = m.FInicio,
                FFinal = m.FFinal,
            })
            .ToList();

        var cargos = lineas.Where(l => l.Op == "E").Sum(l => l.Monto);
        var pagos = lineas.Where(l => l.Op != "E").Sum(l => l.Monto);
        return new EstadoCuentaMemoDto
        {
            Tienda = linea.Tienda,
            Reg = linea.Reg,
            Grupo = grupo,
            Moneda = linea.Moneda,
            Lineas = lineas,
            TotalCargos = cargos,
            TotalPagos = pagos,
            Saldo = cargos - pagos,
            R3 = linea.R3,
            SaldoVencido = linea.DeudaVencida,
        };
    }

    /// <summary>Copia la carta añadiéndole el memorándum anterior del inquilino.</summary>
    private static MemorandumCartaDto ConUltimoMemo(MemorandumCartaDto c, MemorandumPrevio previo) => new()
    {
        CartaId = c.CartaId,
        Clave = c.Clave,
        Nombre = c.Nombre,
        Tiendas = c.Tiendas,
        Piso = c.Piso,
        Dni = c.Dni,
        Ruc = c.Ruc,
        RepresentanteLegal = c.RepresentanteLegal,
        Lineas = c.Lineas,
        TotalSoles = c.TotalSoles,
        TotalDolares = c.TotalDolares,
        EstadosCuenta = c.EstadosCuenta,
        UltimoMemoId = previo.MemorandumEmisionId,
        UltimoMemoNumero = previo.Numero,
        UltimoMemoFecha = previo.Fecha,
        UltimoMemoSoles = previo.TotalSoles,
        UltimoMemoDolares = previo.TotalDolares,
        SinCambios = Math.Abs(previo.TotalSoles - c.TotalSoles) < 0.005m
                     && Math.Abs(previo.TotalDolares - c.TotalDolares) < 0.005m,
    };

    private static MemorandumCartaDto ConEstadosCuenta(MemorandumCartaDto c, IReadOnlyList<EstadoCuentaMemoDto> estados) => new()
    {
        CartaId = c.CartaId,
        Clave = c.Clave,
        Nombre = c.Nombre,
        Tiendas = c.Tiendas,
        Piso = c.Piso,
        Dni = c.Dni,
        Ruc = c.Ruc,
        RepresentanteLegal = c.RepresentanteLegal,
        Lineas = c.Lineas,
        TotalSoles = c.TotalSoles,
        TotalDolares = c.TotalDolares,
        EstadosCuenta = estados,
        UltimoMemoId = c.UltimoMemoId,
        UltimoMemoNumero = c.UltimoMemoNumero,
        UltimoMemoFecha = c.UltimoMemoFecha,
        UltimoMemoSoles = c.UltimoMemoSoles,
        UltimoMemoDolares = c.UltimoMemoDolares,
        SinCambios = c.SinCambios,
    };

    private static MemorandumDocumentoDto ConRegistro(MemorandumDocumentoDto d, int id, DateTime fechaEmision, string? usuario) => new()
    {
        Id = id,
        Tipo = d.Tipo,
        Anio = d.Anio,
        Numero = d.Numero,
        Fecha = d.Fecha,
        FechaTexto = d.FechaTexto,
        Periodo = d.Periodo,
        LecturaHasta = d.LecturaHasta,
        Nota = d.Nota,
        IncluirNota = d.IncluirNota,
        IncluirEstadoCuenta = d.IncluirEstadoCuenta,
        Criterio = d.Criterio,
        Cartas = d.Cartas,
        TotalSoles = d.TotalSoles,
        TotalDolares = d.TotalDolares,
        Emitido = true,
        FechaEmision = fechaEmision,
        Usuario = usuario,
    };

    /// <summary>«19 de Setiembre del 2026», como el encabezado de FoxPro.</summary>
    public static string FechaEnLetras(DateTime fecha)
    {
        var mes = RecibosMantenimientoService.Meses[fecha.Month - 1];
        return $"{fecha.Day} de {mes[0]}{mes[1..].ToLowerInvariant()} del {fecha.Year}";
    }

    private static DateTime? ParseFecha(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var raw = value.Trim();
        string[] formatos = ["yyyy-MM-dd", "dd/MM/yyyy", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.fffZ"];
        if (DateTime.TryParseExact(raw, formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out var exacta))
        {
            return exacta.Date;
        }

        return DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha) ? fecha.Date : null;
    }

    private async Task ValidarAccesoEmpresaAsync(int usuarioId, int empresaId)
    {
        var tieneAcceso = await _empresaRepository.UsuarioTieneAccesoAsync(usuarioId, empresaId);
        if (!tieneAcceso)
        {
            throw new UnauthorizedAccessException("Usuario sin acceso a la galeria seleccionada.");
        }
    }
}
