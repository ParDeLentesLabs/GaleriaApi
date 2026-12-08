using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Application.Services;

public sealed class DeudaService : IDeudaService
{
    private readonly IDeudaRepository _deudaRepository;
    private readonly IEmpresaRepository _empresaRepository;
    private readonly IGastoMantenimientoRepository _gastoMantenimientoRepository;
    private readonly IConceptoEgresoRepository _conceptoEgresoRepository;

    public DeudaService(
        IDeudaRepository deudaRepository,
        IEmpresaRepository empresaRepository,
        IGastoMantenimientoRepository gastoMantenimientoRepository,
        IConceptoEgresoRepository conceptoEgresoRepository)
    {
        _deudaRepository              = deudaRepository;
        _empresaRepository            = empresaRepository;
        _gastoMantenimientoRepository = gastoMantenimientoRepository;
        _conceptoEgresoRepository     = conceptoEgresoRepository;
    }

    private async Task ValidarAccesoAsync(int usuarioId, int empresaId)
    {
        var tieneAcceso = await _empresaRepository.UsuarioTieneAccesoAsync(usuarioId, empresaId);
        if (!tieneAcceso)
            throw new UnauthorizedAccessException("El usuario no tiene acceso a esta empresa.");
    }

    public async Task<(int Insertadas, int Omitidas, int FueraDeContrato)> GenerarDeudasAlquilerAsync(int usuarioId, int empresaId, GenerarDeudasDto dto, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);

        if (dto.Lineas.Count == 0)
            throw new ArgumentException("Debe incluir al menos una línea de deuda.");

        var lineas = dto.Lineas.Select(l => new DeudaLinea
        {
            EmpresaId = empresaId,
            Tienda = l.Tienda.Trim(),
            Reg = l.Reg,
            Piso = l.Piso?.Trim(),
            FechaVencimiento = l.FechaVencimiento,
            Desde = l.Desde,
            Hasta = l.Hasta,
            Importe = l.Importe,
            Mes = l.Mes.Trim(),
            Anno = l.Anno,
            Moneda = l.Moneda.Trim(),
        }).ToList();

        return await _deudaRepository.GenerarLoteAsync(empresaId, lineas, cancellationToken);
    }

    /// <summary>
    /// Genera el cargo como Gastos de Mantenimiento: cargo en CtaCte con el grupo del concepto,
    /// cuota en Movimiento que Cobranzas cobra con el mantenimiento y saldo en SituacionActual.
    /// Antes se grababa solo CtaCte con el código como grupo, así que la deuda no se podía cobrar
    /// ni aparecía en Cta. Cte.; y el número de recibo se leía sin candado ni transacción (con
    /// dos generaciones a la vez salían recibos repetidos) y se asignaba por posición en el rango,
    /// dejando huecos. El generador de mantenimiento numera dentro de la transacción, con
    /// candado, y solo avanza el número cuando graba, como FoxPro (e_agua).
    /// </summary>
    public async Task<DeudasVariasResultadoDto> GenerarDeudasVariasAsync(
        int usuarioId, int empresaId, GenerarDeudasVariasDto dto, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);

        var concepto = await ConceptoAdmitidoAsync(empresaId, dto.CConcepto, cancellationToken);

        // La deuda varia se cobra con el mantenimiento, que es en soles.
        if (Monedas.EsDolares(dto.Moneda))
            throw new ArgumentException("Las deudas varias se cobran con el mantenimiento, en soles.");

        var monto = Math.Round(dto.Monto, 2, MidpointRounding.AwayFromZero);
        if (monto <= 0m || monto > 999_999.99m)
            throw new ArgumentException("El monto debe estar entre 0.01 y 999,999.99.");
        if (dto.FechaVencimiento.Date < dto.FechaEmision.Date)
            throw new ArgumentException("La fecha de vencimiento no puede ser anterior a la de emisión.");

        var tiendas = await TiendasDelRangoAsync(
            empresaId, dto.TiendaDe, dto.TiendaA, dto.Mes, dto.Anno, concepto.Codigo.Trim(), cancellationToken);
        if (tiendas.Count == 0)
            throw new ArgumentException(
                "No hay tiendas con contrato vigente (situación ACTUAL, activas y no libres) en el rango.");

        var resultado = await _gastoMantenimientoRepository.GenerarDeudaAsync(empresaId, new GenerarGastoMantenimientoRequest
        {
            CConcepto        = concepto.Codigo.Trim(),
            // La descripción sale del catálogo, como FoxPro: no la que mande la pantalla.
            Concepto         = DescripcionDe(concepto),
            Mes              = dto.Mes.ToString(),
            Anno             = dto.Anno,
            FechaEmision     = dto.FechaEmision.Date,
            FechaVencimiento = dto.FechaVencimiento.Date,
            LecturaHasta     = null,
            Obs              = string.IsNullOrWhiteSpace(dto.Obs) ? null : dto.Obs.Trim().ToUpperInvariant(),
            NumeroInicial    = 0,
            Lineas           = tiendas.Select(t => new GenerarGastoMantenimientoLinea
            {
                Puesto = t.Puesto.Trim(),
                Reg    = t.Reg,
                Piso   = t.PisoNombre,
                Monto  = monto,
            }).ToList(),
        }, cancellationToken);

        return new DeudasVariasResultadoDto
        {
            Insertadas = resultado.Insertadas,
            Omitidas   = resultado.Omitidas,
            Detalle    = resultado.Detalle.Select(d => new DeudaVariaLineaDto
            {
                Puesto = d.Puesto,
                Monto  = d.Monto,
                Estado = d.Estado,
                Recibo = d.Recibo,
            }).ToList(),
        };
    }

    public async Task<IReadOnlyList<ConceptoDeudaVariaDto>> ListarConceptosDeudasVariasAsync(
        int usuarioId, int empresaId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);

        var conceptos = await _conceptoEgresoRepository.ListarPorEmpresaAsync(empresaId, cancellationToken);
        return conceptos
            .Where(c => string.Equals(c.Tc?.Trim(), "E", StringComparison.OrdinalIgnoreCase))
            .Select(c =>
            {
                var motivo = ConceptosDeudasVarias.MotivoExclusion(c.Codigo, c.Grupo, c.Tc, c.Activo);
                return new ConceptoDeudaVariaDto
                {
                    Codigo      = c.Codigo.Trim(),
                    Descripcion = DescripcionDe(c),
                    Grupo       = (c.Grupo ?? string.Empty).Trim().ToUpperInvariant(),
                    Admitido    = motivo is null,
                    Motivo      = motivo,
                };
            })
            .OrderByDescending(c => c.Admitido)
            .ThenBy(c => c.Codigo, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<TiendaDeudaVariaDto>> VistaPreviaDeudasVariasAsync(
        int usuarioId, int empresaId, string cconcepto, string tiendaDe, string tiendaA, int mes, int anno,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        if (mes is < 1 or > 12)
            throw new ArgumentException("El mes debe estar entre 1 y 12.");
        if (anno is < 2000 or > 2100)
            throw new ArgumentException("El año no es válido.");

        var concepto = await ConceptoAdmitidoAsync(empresaId, cconcepto, cancellationToken);
        var tiendas = await TiendasDelRangoAsync(
            empresaId, tiendaDe, tiendaA, mes, anno, concepto.Codigo.Trim(), cancellationToken);

        return tiendas.Select(t => new TiendaDeudaVariaDto
        {
            Puesto     = t.Puesto.Trim(),
            Reg        = t.Reg,
            Piso       = t.PisoNombre,
            Nombre     = t.Nombre,
            YaGenerada = t.YaGenerada,
            ReciboMes  = string.IsNullOrWhiteSpace(t.ReciboMes) ? null : t.ReciboMes.Trim(),
        }).ToList();
    }

    private static string DescripcionDe(ConceptoEgreso c) =>
        (string.IsNullOrWhiteSpace(c.Cuenta) ? c.Codigo : c.Cuenta).Trim().ToUpperInvariant();

    private async Task<ConceptoEgreso> ConceptoAdmitidoAsync(int empresaId, string? codigo, CancellationToken cancellationToken)
    {
        var cod = codigo?.Trim() ?? string.Empty;
        if (cod.Length == 0)
            throw new ArgumentException("Elija el concepto.");

        var concepto = (await _conceptoEgresoRepository.ListarPorEmpresaAsync(empresaId, cancellationToken))
            .FirstOrDefault(c => string.Equals(c.Codigo?.Trim(), cod, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"El concepto {cod} no existe.");

        var motivo = ConceptosDeudasVarias.MotivoExclusion(concepto.Codigo, concepto.Grupo, concepto.Tc, concepto.Activo);
        if (motivo is not null)
            throw new ArgumentException($"El concepto {cod} no se genera en Deudas Varias. {motivo}");

        return concepto;
    }

    /// <summary>
    /// Tiendas del rango con contrato vigente y no libres, como FoxPro (e_agua: activo≠N y libre
    /// vacío) y las demás generaciones de la web (situación ACTUAL). Antes no se miraba Libre.
    /// </summary>
    private async Task<List<GastoMantenimientoItem>> TiendasDelRangoAsync(
        int empresaId, string? tiendaDe, string? tiendaA, int mes, int anno, string cconcepto,
        CancellationToken cancellationToken)
    {
        var desde = tiendaDe?.Trim().ToUpperInvariant() ?? string.Empty;
        var hasta = tiendaA?.Trim().ToUpperInvariant() ?? string.Empty;
        if (desde.Length == 0 || hasta.Length == 0)
            throw new ArgumentException("Ingrese la primera y la última tienda del rango.");
        if (string.Compare(desde, hasta, StringComparison.OrdinalIgnoreCase) > 0)
            (desde, hasta) = (hasta, desde);

        var padron = await _gastoMantenimientoRepository.ObtenerPadronAsync(empresaId, mes, anno, cconcepto, cancellationToken);
        return padron
            .Where(p => !ReglasTiendaLibre.EsLibre(p.Libre, p.Local, p.Situacion)
                     && string.Compare(p.Puesto.Trim(), desde, StringComparison.OrdinalIgnoreCase) >= 0
                     && string.Compare(p.Puesto.Trim(), hasta, StringComparison.OrdinalIgnoreCase) <= 0)
            .OrderBy(p => p.Puesto.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<CtaCteFilaDto>> BuscarCtaCteRangoAsync(
        int empresaId, string reciboDesde, string reciboHasta, CancellationToken cancellationToken = default)
    {
        var rows = await _deudaRepository.BuscarCtaCteRangoAsync(empresaId, reciboDesde, reciboHasta, cancellationToken);
        return rows.Select(r => new CtaCteFilaDto
        {
            Id        = r.Id,
            Recibo    = r.Recibo,
            Puesto    = r.Puesto,
            Nombre    = r.Nombre,
            Reg       = r.Reg,
            Piso      = r.Piso,
            Grupo     = r.Grupo,
            CConcepto = r.CConcepto,
            Concepto  = r.Concepto,
            Mes       = r.Mes,
            Anno      = r.Anno,
            MontoD    = r.MontoD,
            Moneda    = r.Moneda,
            CuotaId        = r.CuotaId,
            MontoCuota     = r.MontoCuota,
            Pagado         = r.Pagado,
            Descontado     = r.Descontado,
            ReciboCan      = r.ReciboCan,
            EstadoCobro    = r.EstadoCobro,
            Eliminable     = r.Eliminable,
        }).ToList();
    }

    public async Task<EliminarCtaCteResultadoDto> EliminarCtaCteAsync(
        int empresaId, IReadOnlyList<int> ids, CancellationToken cancellationToken = default)
    {
        var distintos = ids.Where(id => id > 0).Distinct().ToList();
        if (distintos.Count == 0)
            throw new ArgumentException("Debe enviar al menos un Id a eliminar.");

        var r = await _deudaRepository.EliminarCtaCteAsync(empresaId, distintos, cancellationToken);
        return new EliminarCtaCteResultadoDto
        {
            Eliminados       = r.Eliminados,
            CuotasEliminadas = r.CuotasEliminadas,
            SaldoRevertido   = r.SaldoRevertido,
        };
    }

    public async Task<IReadOnlyList<CuotaAlquilerDto>> ListarCuotasAlquilerAsync(
        int usuarioId, int empresaId, string tienda, int reg, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        if (string.IsNullOrWhiteSpace(tienda))
            throw new ArgumentException("Indique la tienda.");
        if (reg <= 0)
            throw new ArgumentException("Indique el Reg del contrato.");

        var cuotas = await _deudaRepository.ListarCuotasAlquilerAsync(empresaId, tienda.Trim(), reg, cancellationToken);
        return cuotas.Select(c => new CuotaAlquilerDto
        {
            Id               = c.Id,
            Tienda           = c.Tienda,
            Reg              = c.Reg,
            Mes              = c.Mes,
            Anno             = c.Anno,
            FechaVencimiento = c.FechaVencimiento,
            Desde            = c.Desde,
            Hasta            = c.Hasta,
            Moneda           = c.Moneda,
            Importe          = c.Importe,
            Pagado           = c.Pagado,
            Descontado       = c.Descontado,
            Recibo           = c.Recibo,
            EstadoCobro      = c.EstadoCobro,
            Modificable      = c.Modificable,
        }).ToList();
    }

    public async Task<int> ModificarCuotasAlquilerAsync(
        int usuarioId, int empresaId, ModificarCuotasAlquilerDto dto, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        if (dto.Cuotas.Count == 0)
            throw new ArgumentException("No hay cuotas que cambiar.");
        if (dto.Cuotas.Select(c => c.Id).Distinct().Count() != dto.Cuotas.Count)
            throw new ArgumentException("Una cuota viene repetida.");

        var cambios = new List<CuotaAlquilerCambio>(dto.Cuotas.Count);
        foreach (var c in dto.Cuotas)
        {
            var importe = Math.Round(c.Importe, 2, MidpointRounding.AwayFromZero);
            if (importe <= 0m || importe > 999_999.99m)
                throw new ArgumentException("El importe de cada cuota debe estar entre 0.01 y 999,999.99.");
            if (c.FechaVencimiento.Year is < 2000 or > 2100)
                throw new ArgumentException("La fecha de vencimiento no es válida.");
            cambios.Add(new CuotaAlquilerCambio(c.Id, importe, Monedas.Normalizar(c.Moneda), c.FechaVencimiento.Date));
        }

        return await _deudaRepository.ModificarCuotasAlquilerAsync(empresaId, cambios, cancellationToken);
    }

    public async Task<int> EliminarCuotasAlquilerAsync(
        int usuarioId, int empresaId, IReadOnlyList<int> ids, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        var distintos = ids.Where(id => id > 0).Distinct().ToList();
        if (distintos.Count == 0)
            throw new ArgumentException("Elija al menos una cuota para eliminar.");

        return await _deudaRepository.EliminarCuotasAlquilerAsync(empresaId, distintos, cancellationToken);
    }
}
