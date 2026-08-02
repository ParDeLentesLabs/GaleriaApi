namespace GaleriaApi.Application.Dtos;

public sealed class ConfiguracionGaleriaDto
{
    public int ConfiguracionId { get; set; }
    public int EmpresaId { get; set; }
    public string DocTiposImagenPermitidos { get; set; } = "jpg,jpeg,png,webp";
    public int DocMaxImagenes { get; set; }
    public int DocMaxPDFs { get; set; }
    public int DocTamanioMaximoMB { get; set; }
    public string? RazonSocial { get; set; }
    public string? Ruc { get; set; }
    public string? Direccion { get; set; }
    public string? Telefono { get; set; }
    public string? Email { get; set; }
    public string MonedaDefecto { get; set; } = "SOLES";
    public decimal? TasaMoraDiaria { get; set; }
    public int DiasGraciaVencimiento { get; set; }
    public string PrefixRecibo { get; set; } = "REC";
    public DateTime FechaActualizacion { get; set; }
    public int? ActualizadoPor { get; set; }
}

public sealed class ConfiguracionGaleriaSaveDto
{
    public string DocTiposImagenPermitidos { get; set; } = "jpg,jpeg,png,webp";
    public int DocMaxImagenes { get; set; } = 10;
    public int DocMaxPDFs { get; set; } = 1;
    public int DocTamanioMaximoMB { get; set; } = 10;
    public string? RazonSocial { get; set; }
    public string? Ruc { get; set; }
    public string? Direccion { get; set; }
    public string? Telefono { get; set; }
    public string? Email { get; set; }
    public string MonedaDefecto { get; set; } = "SOLES";
    public decimal? TasaMoraDiaria { get; set; }
    public int DiasGraciaVencimiento { get; set; }
    public string PrefixRecibo { get; set; } = "REC";
}
