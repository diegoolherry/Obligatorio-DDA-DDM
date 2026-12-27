using System.Text.Json.Serialization;
using API_Berruti.Models.Operational;

namespace API_Berruti.DTOs.Operational;

// sinUsar | utilizado | vencido | anulado (camelCase en JSON). FIN-013: anulado = el pago de su compra fue devuelto;
// manda sobre los demás estados y el ticket no sirve para viajar.
public enum EstadoTicket
{
    SinUsar,
    Utilizado,
    Vencido,
    Anulado
}

public sealed class TicketPasajeroDto
{
    public string TicketId { get; set; } = string.Empty;
    public EstadoTicket Estado { get; set; }
    public string ServicioId { get; set; } = string.Empty;
    public string TramoId { get; set; } = string.Empty;
    public string OrigenNombre { get; set; } = string.Empty;
    public string DestinoNombre { get; set; } = string.Empty;
    public DateTime Salida { get; set; }
    public DateTime Llegada { get; set; }
    public PoliticaAsiento PoliticaAsiento { get; set; }
    public int? NumeroAsiento { get; set; }
    public string QrOpaco { get; set; } = string.Empty;
    // Hora UTC del uso; solo con estado «utilizado».
    public DateTime? UsadoUtc { get; set; }
    // FIN-048: solo aparece cuando es verdadero; las respuestas sentadas no cambian.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Parado { get; set; }
}

public sealed class ListaTicketsPasajeroDto
{
    // Sin usar y no vencidos, por salida ascendente.
    public IReadOnlyList<TicketPasajeroDto> Vigentes { get; set; } = [];
    // Utilizados, vencidos y anulados, el más reciente primero.
    public IReadOnlyList<TicketPasajeroDto> Anteriores { get; set; } = [];
}
