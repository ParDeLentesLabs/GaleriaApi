namespace GaleriaApi.Application.Dtos;

public sealed class TiendaDocumentoDto
{
    public int TiendaDocumentoId { get; set; }
    public int TiendaId { get; set; }
    public int UsuarioId { get; set; }
    public string Tipo { get; set; } = "";
    public string NombreOriginal { get; set; } = "";
    public string NombreArchivo { get; set; } = "";
    public string RutaRelativa { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long TamanioBytes { get; set; }
    public DateTime FechaCreacion { get; set; }
}

public sealed class TiendaDocumentoUploadResultDto
{
    public int TiendaDocumentoId { get; set; }
}
