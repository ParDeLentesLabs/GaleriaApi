using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;

namespace GaleriaApi.Application.Services;

public sealed class ConfiguracionGaleriaService : IConfiguracionGaleriaService
{
    private readonly IConfiguracionGaleriaRepository _repository;

    public ConfiguracionGaleriaService(IConfiguracionGaleriaRepository repository)
    {
        _repository = repository;
    }

    public async Task<ConfiguracionGaleriaDto> ObtenerODefaultAsync(int usuarioId, int empresaId, CancellationToken ct = default)
    {
        var config = await _repository.ObtenerPorEmpresaAsync(empresaId, ct);
        return config is null ? BuildDefault(empresaId) : MapToDto(config);
    }

    public async Task<ConfiguracionGaleriaDto> GuardarAsync(int usuarioId, int empresaId, ConfiguracionGaleriaSaveDto dto, CancellationToken ct = default)
    {
        var existing = await _repository.ObtenerPorEmpresaAsync(empresaId, ct);

        var entity = new ConfiguracionGaleria
        {
            EmpresaId                 = empresaId,
            DocTiposImagenPermitidos  = dto.DocTiposImagenPermitidos.Trim(),
            DocMaxImagenes            = dto.DocMaxImagenes,
            DocMaxPDFs                = dto.DocMaxPDFs,
            DocTamanioMaximoMB        = dto.DocTamanioMaximoMB,
            RazonSocial               = dto.RazonSocial?.Trim(),
            Ruc                       = dto.Ruc?.Trim(),
            Direccion                 = dto.Direccion?.Trim(),
            Telefono                  = dto.Telefono?.Trim(),
            Email                     = dto.Email?.Trim(),
            MonedaDefecto             = dto.MonedaDefecto.Trim(),
            TasaMoraDiaria            = dto.TasaMoraDiaria,
            DiasGraciaVencimiento     = dto.DiasGraciaVencimiento,
            PrefixRecibo              = dto.PrefixRecibo.Trim(),
            FechaActualizacion        = DateTime.UtcNow,
            ActualizadoPor            = usuarioId,
            ConfiguracionId           = existing?.ConfiguracionId ?? 0,
        };

        await _repository.UpsertAsync(entity, ct);

        var updated = await _repository.ObtenerPorEmpresaAsync(empresaId, ct);
        return MapToDto(updated!);
    }

    private static ConfiguracionGaleriaDto BuildDefault(int empresaId) => new()
    {
        ConfiguracionId          = 0,
        EmpresaId                = empresaId,
        DocTiposImagenPermitidos = "jpg,jpeg,png,webp",
        DocMaxImagenes           = 10,
        DocMaxPDFs               = 1,
        DocTamanioMaximoMB       = 10,
        MonedaDefecto            = "SOLES",
        DiasGraciaVencimiento    = 0,
        PrefixRecibo             = "REC",
        FechaActualizacion       = DateTime.UtcNow,
    };

    private static ConfiguracionGaleriaDto MapToDto(ConfiguracionGaleria c) => new()
    {
        ConfiguracionId          = c.ConfiguracionId,
        EmpresaId                = c.EmpresaId,
        DocTiposImagenPermitidos = c.DocTiposImagenPermitidos,
        DocMaxImagenes           = c.DocMaxImagenes,
        DocMaxPDFs               = c.DocMaxPDFs,
        DocTamanioMaximoMB       = c.DocTamanioMaximoMB,
        RazonSocial              = c.RazonSocial,
        Ruc                      = c.Ruc,
        Direccion                = c.Direccion,
        Telefono                 = c.Telefono,
        Email                    = c.Email,
        MonedaDefecto            = c.MonedaDefecto,
        TasaMoraDiaria           = c.TasaMoraDiaria,
        DiasGraciaVencimiento    = c.DiasGraciaVencimiento,
        PrefixRecibo             = c.PrefixRecibo,
        FechaActualizacion       = c.FechaActualizacion,
        ActualizadoPor           = c.ActualizadoPor,
    };
}
