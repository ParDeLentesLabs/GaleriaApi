using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Application.Services;

public sealed class GastosService : IGastosService
{
    private readonly IGastosRepository _repo;

    public GastosService(IGastosRepository repo)
    {
        _repo = repo;
    }

    public Task<IReadOnlyList<string>> ObtenerTiposDocumentoAsync(int empresaId, CancellationToken ct = default)
        => _repo.ObtenerTiposDocumentoAsync(empresaId, ct);

    public async Task<GastoDto?> ObtenerGastoAsync(int empresaId, string documento, string recibo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(documento) || string.IsNullOrWhiteSpace(recibo))
            return null;
        return await _repo.ObtenerGastoAsync(empresaId, documento.Trim(), recibo.Trim(), ct);
    }

    public Task<string?> ObtenerAfiliadoPorDniAsync(int empresaId, string dni, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(dni)) return Task.FromResult<string?>(null);
        return _repo.ObtenerAfiliadoPorDniAsync(empresaId, dni.Trim(), ct);
    }

    public async Task<GastoDto> GrabarGastoAsync(int empresaId, GrabarGastoDto dto, string usuario, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(dto.Documento)) throw new ArgumentException("El documento es obligatorio.");
        if (string.IsNullOrWhiteSpace(dto.Recibo))    throw new ArgumentException("El número de recibo es obligatorio.");
        if (dto.MontoS < 0 || dto.MontoD < 0)         throw new ArgumentException("Los montos no pueden ser negativos.");

        // El mes, el año y la fecha van a columnas cortas o con rango: un texto o un número fuera de medida respondía 500,
        // y un monto de 0,001 quedaba en 0,00 (B-04 y B-07 del CODIGO 123).
        var mes = dto.Mes?.Trim();
        if (!string.IsNullOrEmpty(mes) && (mes.Length > 2 || !int.TryParse(mes, out var numeroMes) || ReglasDeDatos.MotivoMes(numeroMes) is not null))
            throw new ArgumentException("El mes debe ser un número del 1 al 12.");
        ReglasDeDatos.Exigir(
            ReglasDeDatos.MotivoMonto(dto.MontoS > 0 ? dto.MontoS : dto.MontoD),
            dto.Anno is { } anno ? ReglasDeDatos.MotivoAnno(anno) : null,
            ReglasDeDatos.MotivoFecha(dto.Fecha, "la fecha del gasto"));

        return await _repo.GrabarGastoAsync(empresaId, dto, usuario, ct);
    }

    public async Task<bool> EliminarGastoAsync(int empresaId, string documento, string recibo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(documento) || string.IsNullOrWhiteSpace(recibo))
            throw new ArgumentException("Documento y recibo son obligatorios.");
        // Antes devolvia 204 aunque no existiera el gasto: no habia forma de saber si
        // el documento estaba mal escrito o si de verdad se borro.
        var filas = await _repo.EliminarGastoAsync(empresaId, documento.Trim(), recibo.Trim(), ct);
        return filas > 0;
    }
}
