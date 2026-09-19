namespace GaleriaApi.Domain.Entities;

public sealed class SerieRecibo
{
    public int SerieId { get; set; }
    public int EmpresaId { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public string Prefijo { get; set; } = string.Empty;
    public int NumeroActual { get; set; }
    public bool Activa { get; set; } = true;
    public DateTime FechaCreacion { get; set; }

    /// <summary>Número que le toca al próximo recibo, calculado de los ya emitidos.</summary>
    public int ProximoNumero { get; set; }
}
