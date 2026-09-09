using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;

namespace GaleriaApi.Application.Services;

public sealed class DeudaService : IDeudaService
{
    private readonly IDeudaRepository _deudaRepository;
    private readonly IEmpresaRepository _empresaRepository;
    private readonly IPadronRepository  _padronRepository;

    public DeudaService(
        IDeudaRepository deudaRepository,
        IEmpresaRepository empresaRepository,
        IPadronRepository padronRepository)
    {
        _deudaRepository   = deudaRepository;
        _empresaRepository = empresaRepository;
        _padronRepository  = padronRepository;
    }

    public async Task<(int Insertadas, int Omitidas, int FueraDeContrato)> GenerarDeudasAlquilerAsync(int usuarioId, int empresaId, GenerarDeudasDto dto, CancellationToken cancellationToken = default)
    {
        var tieneAcceso = await _empresaRepository.UsuarioTieneAccesoAsync(usuarioId, empresaId);
        if (!tieneAcceso)
            throw new UnauthorizedAccessException("El usuario no tiene acceso a esta empresa.");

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

    public async Task<int> GenerarDeudasVariasAsync(int empresaId, GenerarDeudasVariasDto dto, CancellationToken cancellationToken = default)
    {
        // Obtiene tiendas ACTUAL en el rango solicitado
        var todasTiendas = await _padronRepository.ListarPorEmpresaAsync(empresaId, cancellationToken);
        var enRango = todasTiendas
            .Where(t =>
                t.Activo &&
                string.Equals(t.Situacion?.Trim(), "ACTUAL", StringComparison.OrdinalIgnoreCase) &&
                string.Compare(t.Puesto.Trim(), dto.TiendaDe.Trim(), StringComparison.OrdinalIgnoreCase) >= 0 &&
                string.Compare(t.Puesto.Trim(), dto.TiendaA.Trim(),  StringComparison.OrdinalIgnoreCase) <= 0)
            .ToList();

        if (enRango.Count == 0)
            throw new ArgumentException("No hay tiendas activas en el rango especificado.");

        // Próximo número de recibo — usa el máximo actual en CtaCte
        int nextRecibo = await _deudaRepository.ObtenerProximoReciboCtaCteAsync(empresaId, cancellationToken);

        var lineas = enRango.Select((t, i) => new CtaCteLinea
        {
            Puesto           = t.Puesto.Trim(),
            Reg              = t.Reg ?? 0,
            Piso             = (t.PisoTexto ?? t.PisoNombre)?.Trim(),
            CConcepto        = dto.CConcepto.Trim().ToUpper(),
            Concepto         = dto.Concepto.Trim().ToUpper(),
            Grupo            = dto.CConcepto.Trim().ToUpper(),
            Mes              = dto.Mes,
            Anno             = dto.Anno,
            Monto            = dto.Monto,
            Moneda           = dto.Moneda.Trim().ToUpper(),
            Recibo           = (nextRecibo + i).ToString().PadLeft(8, '0'),
            FechaEmision     = dto.FechaEmision,
            FechaVencimiento = dto.FechaVencimiento,
            Obs              = dto.Obs,
        }).ToList();

        return await _deudaRepository.GenerarCtaCteAsync(empresaId, lineas, cancellationToken);
    }

    public async Task<int> GenerarArbitriosAsync(int empresaId, GenerarArbitriosDto dto, CancellationToken cancellationToken = default)
    {
        if (dto.Lineas.Count == 0)
            throw new ArgumentException("Debe incluir al menos una línea de arbitrio.");

        var lineas = dto.Lineas.Select((l, i) => new CtaCteLinea
        {
            Puesto           = l.Puesto.Trim(),
            Reg              = l.Reg,
            Piso             = l.Piso?.Trim(),
            CConcepto        = "ARB",
            Concepto         = "ARBITRIO",
            Grupo            = "ARBITRIO",
            Mes              = dto.Mes,
            Anno             = dto.Anno,
            Monto            = l.Monto,
            Moneda           = "MN",
            Recibo           = (dto.NumeroInicial + i).ToString().PadLeft(8, '0'),
            FechaEmision     = dto.FechaEmision,
            FechaVencimiento = dto.FechaVencimiento,
        }).ToList();

        return await _deudaRepository.GenerarCtaCteAsync(empresaId, lineas, cancellationToken);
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
        }).ToList();
    }

    public Task<int> EliminarCtaCteAsync(int empresaId, IReadOnlyList<int> ids, CancellationToken cancellationToken = default)
        => _deudaRepository.EliminarCtaCteAsync(empresaId, ids, cancellationToken);
}
