namespace API_Berruti.DTOs.Assistant;

public class MensajeAsistenteDto
{
    // "pasajero" o "asistente".
    public string Rol { get; set; } = string.Empty;
    public string Contenido { get; set; } = string.Empty;
    public DateTime Fecha { get; set; }
}
