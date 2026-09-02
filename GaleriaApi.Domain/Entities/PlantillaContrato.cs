namespace GaleriaApi.Domain.Entities;

public class ClausulaContrato
{
    public string Numero { get; set; } = string.Empty;   // "PRIMERO", "SEGUNDO", …
    public string Cuerpo { get; set; } = string.Empty;
}

public class PlantillaContrato
{
    public int Id { get; set; }
    public int EmpresaId { get; set; }
    public List<ClausulaContrato> Clausulas { get; set; } = [];
    public DateTime FechaModificacion { get; set; }
    public string? ModificadoPor { get; set; }
}
