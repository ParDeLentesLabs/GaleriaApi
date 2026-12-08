using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

/// <summary>Cierre de caja por día (manual o automático a las 00:00 de Lima) y control de los días cerrados.</summary>
public interface ICajaCierreService
{
    Task<CajaCierresDto> ListarAsync(int empresaId, DateTime? desde, DateTime? hasta, CancellationToken ct = default);

    /// <summary>Cierra la caja de hoy (la administración). Si ya estaba cerrada, devuelve ese cierre.</summary>
    Task<CajaDiaDto> CerrarHoyAsync(int empresaId, int usuarioId, string usuario, CancellationToken ct = default);

    /// <summary>
    /// Antes de cambiar la caja de <paramref name="dia"/>: lanza <see cref="CajaCerradaException"/> si el día está cerrado
    /// y no se puede (sin permiso o sin motivo). Devuelve el motivo limpio cuando hay que anotar una reapertura, o null si
    /// el día está abierto.
    /// </summary>
    Task<string?> VerificarAsync(int empresaId, DateTime dia, bool esAdministrador, string? motivo, string accion, CancellationToken ct = default);

    Task RegistrarReaperturaAsync(int empresaId, DateTime dia, string accion, string? recibo, string motivo, int usuarioId, string usuario, CancellationToken ct = default);

    /// <summary>Fecha del recibo o egreso (para verificar antes de anularlo).</summary>
    Task<DateTime?> FechaDeReciboAsync(int empresaId, string recibo, CancellationToken ct = default);

    /// <summary>Cierre automático: cierra los días anteriores a hoy con movimientos y sin cierre, en todas las galerías.</summary>
    Task<int> CerrarDiasPasadosAsync(CancellationToken ct = default);
}

/// <summary>La caja del día está cerrada. <see cref="Codigo"/>: CAJA_CERRADA (sin permiso) o CAJA_CERRADA_MOTIVO (falta el motivo).</summary>
public sealed class CajaCerradaException : Exception
{
    public string Codigo { get; }

    public CajaCerradaException(string codigo, string mensaje) : base(mensaje)
    {
        Codigo = codigo;
    }
}
