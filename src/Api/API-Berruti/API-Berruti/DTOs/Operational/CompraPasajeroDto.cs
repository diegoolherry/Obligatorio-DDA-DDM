using API_Berruti.Models.Operational;

namespace API_Berruti.DTOs.Operational;

// FIN-019: una compra confirmada del pasajero con los tickets emitidos, en el orden de los tramos.
public sealed class CompraPasajeroDto
{
    public string CompraId { get; set; } = string.Empty;
    public DateTime ConfirmadoUtc { get; set; }
    public decimal ImporteTotal { get; set; }
    public string Moneda { get; set; } = string.Empty;
    public EstadoPago EstadoPago { get; set; }
    // Itinerario: origen del primer tramo, destino del último y salida del primero (hora local de Uruguay).
    public string OrigenNombre { get; set; } = string.Empty;
    public string DestinoNombre { get; set; } = string.Empty;
    public DateTime? Salida { get; set; }
    public IReadOnlyList<TicketPasajeroDto> Tickets { get; set; } = [];
}
