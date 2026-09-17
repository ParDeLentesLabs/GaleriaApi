using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos;

public sealed class DescuentoDto
{
    public int      Id              { get; set; }
    public string   Tienda          { get; set; } = string.Empty;
    public int?     Reg             { get; set; }
    public string?  Inquilino       { get; set; }
    public string?  FechaInicio     { get; set; }
    public decimal  DescuentoMant   { get; set; }
    public decimal  DescuentoArb    { get; set; }
    public decimal  Total           { get; set; }
    public decimal? PagoMensual     { get; set; }
    public decimal? TotalMensual    { get; set; }
    public bool     Activo          { get; set; }
    public bool     Aplicado        { get; set; }
    public int?     Mes             { get; set; }
    public int?     Anno            { get; set; }
    public string?  FechaAplicacion { get; set; }
    public string?  Usuario         { get; set; }
}

/// <summary>Contrato que empieza a mitad de mes y el descuento que le corresponde.</summary>
public sealed class DescuentoCalculadoDto
{
    public int     PadronId          { get; init; }
    public string  Tienda            { get; init; } = string.Empty;
    public int     Reg               { get; init; }
    public string? Inquilino         { get; init; }
    public string? Piso              { get; init; }
    public string  FechaInicio       { get; init; } = string.Empty;
    public bool    EsRenovacion      { get; init; }
    public int     DiasSinOcupar     { get; init; }
    public int     DiasMes           { get; init; }

    /// <summary>Mantenimiento del mes de inicio, tal como se generó.</summary>
    public decimal Mantenimiento     { get; init; }
    /// <summary>Lo que ya se cobró de ese mantenimiento.</summary>
    public decimal PagadoMes         { get; init; }
    public bool    MesCancelado      { get; init; }
    /// <summary>(días sin ocupar × mantenimiento ÷ días del mes).</summary>
    public decimal Sugerido          { get; init; }

    /// <summary>POR_APLICAR, APLICADO, SIN_MANTENIMIENTO o SIN_DEUDA_PENDIENTE.</summary>
    public string  Estado            { get; init; } = string.Empty;

    /// <summary>Cuota que recibiría (o recibió) el descuento.</summary>
    public int?    CuotaDestinoId    { get; init; }
    public int?    MesDestino        { get; init; }
    public int?    AnnoDestino       { get; init; }
    public decimal? SaldoDestino     { get; init; }
    /// <summary>Mayor descuento que admite la cuota de destino sin dejarla en cero.</summary>
    public decimal MaximoDescuento   { get; init; }

    public int?    DescuentoId       { get; init; }
    public decimal DescuentoAplicado { get; init; }
    public string? FechaAplicacion   { get; init; }
    public string? UsuarioAplicacion { get; init; }
}

public sealed class DescuentoSolicitudDto
{
    [Range(1, int.MaxValue)] public int Reg { get; init; }
    [Range(0.01, 1_000_000)] public decimal Descuento { get; init; }
}

public sealed class AplicarDescuentosDto
{
    [Range(1, 12)]       public int Mes  { get; init; }
    [Range(2000, 2100)]  public int Anno { get; init; }
    [Required] [MinLength(1)] public List<DescuentoSolicitudDto> Filas { get; init; } = [];
}

public sealed class DescuentoAplicadoDto
{
    public int     DescuentoId  { get; init; }
    public string  Tienda       { get; init; } = string.Empty;
    public int     Reg          { get; init; }
    public decimal Descuento    { get; init; }
    public int     Mes          { get; init; }
    public int     Anno         { get; init; }
    public decimal MontoAntes   { get; init; }
    public decimal MontoNuevo   { get; init; }
    public bool    CuotaSaldada { get; init; }
}

public sealed class DescuentoQuitadoDto
{
    public int     DescuentoId { get; init; }
    public string  Tienda      { get; init; } = string.Empty;
    public int     Reg         { get; init; }
    public decimal Restituido  { get; init; }
}
