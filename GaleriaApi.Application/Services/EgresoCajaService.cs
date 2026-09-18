using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;

namespace GaleriaApi.Application.Services;

public sealed class EgresoCajaService : IEgresoCajaService
{
    private readonly ICobranzaRepository _repository;
    private readonly IEmpresaRepository _empresaRepository;

    public EgresoCajaService(ICobranzaRepository repository, IEmpresaRepository empresaRepository)
    {
        _repository = repository;
        _empresaRepository = empresaRepository;
    }

    public async Task<EgresoCajaDto?> ObtenerPorReciboAsync(int usuarioId, int empresaId, string recibo, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        if (string.IsNullOrWhiteSpace(recibo))
            throw new ArgumentException("El número de recibo es obligatorio.");

        var item = await _repository.ObtenerEgresoCajaPorReciboAsync(empresaId, recibo.Trim(), cancellationToken);
        return item is null ? null : Map(item);
    }

    public async Task<EgresoCajaDto> GrabarAsync(int usuarioId, int empresaId, GrabarEgresoCajaDto dto, string usuario, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        if (dto.Monto <= 0)
            throw new ArgumentException("El monto debe ser mayor a cero.");

        var grupo = string.IsNullOrWhiteSpace(dto.Grupo) ? string.Empty : dto.Grupo.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(dto.Concepto))
            throw new ArgumentException("El concepto es obligatorio.");

        var (movimientoId, recibo) = await _repository.GrabarEgresoCajaAsync(
            empresaId,
            dto.Recibo,
            dto.Fecha,
            dto.Codigo,
            dto.Ccodigo,
            dto.Dni,
            dto.Afiliado,
            dto.Concepto,
            grupo,
            dto.Monto,
            dto.Moneda,
            dto.Reg,
            dto.Obs,
            usuario,
            dto.Efectivo,
            dto.Cheque,
            dto.Banco,
            dto.Ctacte,
            cancellationToken);

        var saved = await _repository.ObtenerEgresoCajaPorReciboAsync(empresaId, recibo, cancellationToken)
                   ?? throw new InvalidOperationException("No se pudo recuperar el egreso grabado.");

        return Map(saved);
    }

    public async Task<bool> AnularAsync(int usuarioId, int empresaId, string recibo, string usuario, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        if (string.IsNullOrWhiteSpace(recibo))
            throw new ArgumentException("El número de recibo es obligatorio.");

        // Devolvia 204 aunque el recibo no existiera: el usuario creia haber anulado algo.
        var filas = await _repository.AnularEgresoCajaAsync(empresaId, recibo.Trim(), usuario, cancellationToken);
        return filas > 0;
    }

    private async Task ValidarAccesoEmpresaAsync(int usuarioId, int empresaId)
    {
        var tieneAcceso = await _empresaRepository.UsuarioTieneAccesoAsync(usuarioId, empresaId);
        if (!tieneAcceso)
            throw new UnauthorizedAccessException("Usuario sin acceso a la galeria seleccionada.");
    }

    private static EgresoCajaDto Map(EgresoCajaMovimiento item) => new()
    {
        MovimientoId = item.MovimientoId,
        Recibo       = item.Recibo ?? string.Empty,
        Fecha        = item.Fecha,
        Codigo       = item.Codigo,
        Ccodigo      = item.CCodigo,
        Dni          = item.DNI,
        Afiliado     = item.Afiliado,
        Concepto     = item.Concepto,
        Grupo        = item.Grupo,
        MontoS       = item.MontoS ?? 0,
        MontoD       = item.MontoD ?? 0,
        Moneda       = item.Moneda,
        Reg          = item.Reg,
        Obs          = item.Obs,
        Serie        = item.Serie,
        Estado       = item.Estado,
        FechaAnu     = item.FechaAnu,
    };
}