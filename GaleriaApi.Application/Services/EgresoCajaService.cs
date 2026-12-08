using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Application.Services;

public sealed class EgresoCajaService : IEgresoCajaService
{
    private readonly ICobranzaRepository _repository;
    private readonly IEmpresaRepository _empresaRepository;
    private readonly ITipoCambioDiaRepository _tipoCambioDiaRepository;
    private readonly ICajaCierreService _caja;

    public EgresoCajaService(
        ICobranzaRepository repository,
        IEmpresaRepository empresaRepository,
        ITipoCambioDiaRepository tipoCambioDiaRepository,
        ICajaCierreService caja)
    {
        _repository = repository;
        _empresaRepository = empresaRepository;
        _tipoCambioDiaRepository = tipoCambioDiaRepository;
        _caja = caja;
    }

    public async Task<EgresoCajaDto?> ObtenerPorReciboAsync(int usuarioId, int empresaId, string recibo, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        if (string.IsNullOrWhiteSpace(recibo))
            throw new ArgumentException("El número de recibo es obligatorio.");

        var item = await _repository.ObtenerEgresoCajaPorReciboAsync(empresaId, recibo.Trim(), cancellationToken);
        return item is null ? null : Map(item);
    }

    public async Task<EgresoCajaDto> GrabarAsync(int usuarioId, int empresaId, GrabarEgresoCajaDto dto, string usuario, CancellationToken cancellationToken = default, bool esAdministrador = false)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        // Un monto de 0,001 se guardaba como 0,00 y una fecha del año 1 rompía el reporte (B-07 del CODIGO 123).
        ReglasDeDatos.Exigir(
            ReglasDeDatos.MotivoMonto(dto.Monto),
            ReglasDeDatos.MotivoFecha(dto.Fecha, "la fecha del egreso"));

        var grupo = string.IsNullOrWhiteSpace(dto.Grupo) ? string.Empty : dto.Grupo.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(dto.Concepto))
            throw new ArgumentException("El concepto es obligatorio.");

        // Como el cobro: un egreso en dólares se registra con el tipo de cambio que la oficina
        // cargó ese día y guarda cuál fue, así su equivalente en soles no cambia aunque después
        // se corrija el valor del día. Si solo se corrige otro dato, conserva el que ya tenía.
        var existente = string.IsNullOrWhiteSpace(dto.Recibo)
            ? null
            : await _repository.ObtenerEgresoCajaPorReciboAsync(empresaId, dto.Recibo.Trim(), cancellationToken);
        // Caja cerrada: un egreso nuevo con esa fecha, o la corrección de uno de ese día, lo hace la administración con motivo.
        string? motivoCaja = null;
        if (existente?.Fecha is { } fechaAntes && fechaAntes.Date != dto.Fecha.Date)
            motivoCaja = await _caja.VerificarAsync(empresaId, fechaAntes, esAdministrador, dto.MotivoCajaCerrada, "corregir un egreso", cancellationToken);
        motivoCaja = await _caja.VerificarAsync(empresaId, dto.Fecha, esAdministrador, dto.MotivoCajaCerrada,
            existente is null ? "grabar un egreso" : "corregir un egreso", cancellationToken) ?? motivoCaja;

        var conservarTipoCambio = ReglasTipoCambioDia.EgresoConservaTipoCambio(
            existente is null, existente?.Moneda, existente?.Fecha, dto.Moneda, dto.Fecha);

        TipoCambioDia? delDia = null;
        // Uno anulado no se toca: lo rechaza el guardado con su propio motivo.
        if (Monedas.EsDolares(dto.Moneda) && !conservarTipoCambio && existente is not { Estado: false })
        {
            // La cabecera solo carga el de hoy: el de otro día se carga en el mantenimiento.
            var dondeCargarlo = dto.Fecha.Date == HoraPeru.Hoy()
                ? "Cárgalo arriba, en el recuadro «Sin cargar», o en Mantenimiento → Tipo de Cambio."
                : "El de otro día se carga en Mantenimiento → Tipo de Cambio, con esa fecha.";
            delDia = await _tipoCambioDiaRepository.ObtenerVigenteAsync(empresaId, dto.Fecha.Date, cancellationToken)
                ?? throw new ArgumentException(
                    $"Falta el tipo de cambio del {dto.Fecha:dd/MM/yyyy}: sin él no se puede registrar un egreso en dólares. {dondeCargarlo}");
        }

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
            delDia?.Valor,
            delDia?.TipoCambioDiaId,
            conservarTipoCambio,
            cancellationToken);

        var saved = await _repository.ObtenerEgresoCajaPorReciboAsync(empresaId, recibo, cancellationToken)
                   ?? throw new InvalidOperationException("No se pudo recuperar el egreso grabado.");

        if (motivoCaja is not null)
            await _caja.RegistrarReaperturaAsync(empresaId, dto.Fecha, "EGRESO", recibo, motivoCaja, usuarioId, usuario, cancellationToken);

        return Map(saved);
    }

    public async Task<bool> AnularAsync(int usuarioId, int empresaId, string recibo, string usuario, string? motivo = null, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        if (string.IsNullOrWhiteSpace(recibo))
            throw new ArgumentException("El número de recibo es obligatorio.");

        var motivoLimpio = ReglasAnulacionRecibo.NormalizarMotivo(motivo);

        // Egreso de un día con la caja cerrada: el mismo motivo de la anulación, y queda como «caja reabierta».
        var fechaEgreso = await _caja.FechaDeReciboAsync(empresaId, recibo.Trim(), cancellationToken);
        var motivoCaja = fechaEgreso is { } fe
            ? await _caja.VerificarAsync(empresaId, fe, esAdministrador: true, motivoLimpio, "anular un egreso", cancellationToken)
            : null;

        // Devolvia 204 aunque el recibo no existiera: el usuario creia haber anulado algo.
        var filas = await _repository.AnularEgresoCajaAsync(empresaId, usuarioId, recibo.Trim(), usuario, motivoLimpio, cancellationToken);
        if (filas > 0 && motivoCaja is not null && fechaEgreso is { } fea)
            await _caja.RegistrarReaperturaAsync(empresaId, fea, "ANULACION_EGRESO", recibo.Trim(), motivoCaja, usuarioId, usuario, cancellationToken);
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
        TipoCambio      = item.TipoCambio,
        TipoCambioDiaId = item.TipoCambioDiaId,
    };
}