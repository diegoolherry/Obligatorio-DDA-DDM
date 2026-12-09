namespace API_Berruti.Models.Administration;

public sealed class AuditoriaAdministrativa
{
    public long Id { get; set; }
    public string ActorUsuarioId { get; set; } = string.Empty;
    public DateTime FechaUtc { get; set; }
    public string Accion { get; set; } = string.Empty;
    public string Recurso { get; set; } = string.Empty;
    public string IdentificadorPublicoObjetivo { get; set; } = string.Empty;
    public string DetalleSeguro { get; set; } = string.Empty;
}
