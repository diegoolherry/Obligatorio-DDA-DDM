namespace API_Berruti.DTOs.Assistant;

public class SugerenciaViajeDto
{
    public string OrigenId { get; set; } = string.Empty;
    public string OrigenNombre { get; set; } = string.Empty;
    public string DestinoId { get; set; } = string.Empty;
    public string DestinoNombre { get; set; } = string.Empty;
    public DateOnly Fecha { get; set; }
    // Horas locales de Uruguay, como en la búsqueda de itinerarios.
    public DateTime Salida { get; set; }
    public DateTime Llegada { get; set; }
    public decimal PrecioTotal { get; set; }
    public bool PrecioEstimado { get; set; }
    public bool ConTransbordo { get; set; }
}
