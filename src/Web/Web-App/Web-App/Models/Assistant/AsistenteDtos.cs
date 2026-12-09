namespace Web_App.Models.Assistant;

// Copias del contrato C1 de la API (api/asistente). No se comparte código con la API ni con OpenRouter.
public class PreguntaAsistenteDto
{
    public Guid ConversacionId { get; set; }
    public string Pregunta { get; set; } = string.Empty;
}

public class RespuestaAsistenteDto
{
    public Guid ConversacionId { get; set; }
    public string Respuesta { get; set; } = string.Empty;
    public List<SugerenciaViajeDto> Sugerencias { get; set; } = [];
}

// Todos los valores provienen de la búsqueda real de itinerarios de la API, nunca del texto del modelo.
public class SugerenciaViajeDto
{
    public string OrigenId { get; set; } = string.Empty;
    public string OrigenNombre { get; set; } = string.Empty;
    public string DestinoId { get; set; } = string.Empty;
    public string DestinoNombre { get; set; } = string.Empty;
    public DateOnly Fecha { get; set; }
    public DateTime Salida { get; set; }
    public DateTime Llegada { get; set; }
    public decimal PrecioTotal { get; set; }
    public bool PrecioEstimado { get; set; }
    public bool ConTransbordo { get; set; }
}

public class MensajeAsistenteDto
{
    public string Rol { get; set; } = string.Empty;
    public string Contenido { get; set; } = string.Empty;
    public DateTime Fecha { get; set; }
}
