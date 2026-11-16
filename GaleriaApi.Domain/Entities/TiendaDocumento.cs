namespace GaleriaApi.Domain.Entities;

public sealed class TiendaDocumento
{
    public int TiendaDocumentoId { get; set; }
    public int TiendaId { get; set; }
    public int UsuarioId { get; set; }
    public string Tipo { get; set; } = "ADJUNTO";
    public string NombreOriginal { get; set; } = "";
    public string NombreArchivo { get; set; } = "";
    public string RutaRelativa { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long TamanioBytes { get; set; }
    public DateTime FechaCreacion { get; set; }
}
