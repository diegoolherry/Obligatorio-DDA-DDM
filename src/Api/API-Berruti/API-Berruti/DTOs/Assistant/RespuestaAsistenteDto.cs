namespace API_Berruti.DTOs.Assistant;

public class RespuestaAsistenteDto
{
    public Guid ConversacionId { get; set; }
    public string Respuesta { get; set; } = string.Empty;
    // Viajes verificados contra la búsqueda real de itinerarios; nunca salen del texto del modelo.
    public List<SugerenciaViajeDto> Sugerencias { get; set; } = [];
}
