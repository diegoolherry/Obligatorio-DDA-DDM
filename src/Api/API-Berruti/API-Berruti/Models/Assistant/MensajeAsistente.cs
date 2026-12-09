namespace API_Berruti.Models.Assistant;

// FIN-022: un mensaje de una conversación del asistente. Rol: "pasajero" o "asistente". PasajeroId es el identificador público (claim).
public class MensajeAsistente
{
    public long Id { get; set; }
    public Guid ConversacionId { get; set; }
    public string PasajeroId { get; set; } = string.Empty;
    public string Rol { get; set; } = string.Empty;
    public string Contenido { get; set; } = string.Empty;
    public DateTime FechaUtc { get; set; }
}
