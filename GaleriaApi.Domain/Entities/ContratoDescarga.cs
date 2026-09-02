namespace GaleriaApi.Domain.Entities;

public class ContratoDescarga
{
    public int Id { get; set; }
    public int EmpresaId { get; set; }
    public int PadronId { get; set; }
    public string TipoArchivo { get; set; } = string.Empty; // "WORD" | "PDF"
    public DateTime FechaDescarga { get; set; }
    public string? Usuario { get; set; }
}
