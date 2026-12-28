using Web_App.Models.Operational;

namespace Web_App.Models.Purchase;

// FIN-019: contrato de GET /api/compras (enums en camelCase).
public enum EstadoTicket { SinUsar, Utilizado, Vencido, Anulado }

public sealed class TicketPasajeroDto
{
    public string TicketId { get; set; } = string.Empty;
    public EstadoTicket Estado { get; set; }
    public string ServicioId { get; set; } = string.Empty;
    public string TramoId { get; set; } = string.Empty;
    public string OrigenNombre { get; set; } = string.Empty;
    public string DestinoNombre { get; set; } = string.Empty;
    // Hora local de Uruguay.
    public DateTime Salida { get; set; }
    public DateTime Llegada { get; set; }
    public PoliticaAsiento PoliticaAsiento { get; set; }
    public int? NumeroAsiento { get; set; }
    public bool Parado { get; set; }
    public string QrOpaco { get; set; } = string.Empty;
    public DateTime? UsadoUtc { get; set; }
}

public sealed class CompraPasajeroDto
{
    public string CompraId { get; set; } = string.Empty;
    public DateTime ConfirmadoUtc { get; set; }
    public decimal ImporteTotal { get; set; }
    public string Moneda { get; set; } = string.Empty;
    public EstadoPago EstadoPago { get; set; }
    public string OrigenNombre { get; set; } = string.Empty;
    public string DestinoNombre { get; set; } = string.Empty;
    public DateTime? Salida { get; set; }
    public List<TicketPasajeroDto> Tickets { get; set; } = [];
}
