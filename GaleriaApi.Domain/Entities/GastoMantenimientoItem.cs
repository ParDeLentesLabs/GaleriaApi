namespace GaleriaApi.Domain.Entities;

public sealed class GastoMantenimientoItem
{
    public string Puesto       { get; set; } = string.Empty;
    public string PisoNombre   { get; set; } = string.Empty;

    /// <summary>Nombre del cliente que ocupa la tienda; si no hay inquilino, el del padron.</summary>
    public string Nombre       { get; set; } = string.Empty;

    /// <summary>Nombre propio del padron, que suele ser el del local ("LOCAL 101").</summary>
    public string Local        { get; set; } = string.Empty;

    /// <summary>true cuando el nombre viene de un inquilino y no del padron.</summary>
    public bool   TieneCliente { get; set; }

    /// <summary>true cuando no hay a quien cobrarle: el nombre es la etiqueta del local.</summary>
    public bool   SinCliente   { get; set; }

    public decimal Metraje     { get; set; }
    public decimal Varios      { get; set; }
    public string Situacion    { get; set; } = string.Empty;
    public int Reg             { get; set; }
    public string Libre        { get; set; } = string.Empty;

    // Estado del mes consultado. Solo se llena cuando se piden mes, anno y concepto.
    public decimal MontoMes    { get; set; }
    public bool    YaGenerada  { get; set; }
    public string  ReciboMes   { get; set; } = string.Empty;
    public decimal PagadoMes   { get; set; }
    public bool    CobradaMes  { get; set; }
}
