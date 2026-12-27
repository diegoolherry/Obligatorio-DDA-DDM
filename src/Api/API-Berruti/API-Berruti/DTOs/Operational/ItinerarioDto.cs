using System.Text.Json.Serialization;
using API_Berruti.Models.Operational;

namespace API_Berruti.DTOs.Operational;

// Contrato de salida de la búsqueda pública de itinerarios. Las horas son locales de Uruguay, sin UTC.
public class ItinerarioDto
{
    public DateTime Salida { get; set; }
    public DateTime Llegada { get; set; }
    public decimal PrecioTotal { get; set; }
    // FIN-017 S5/S6: true si algún tramo usa una tarifa estimada; la salida/llegada siguen a la primera/última hora del recorrido.
    public bool PrecioEstimado { get; set; }
    public bool SalidaEstimada { get; set; }
    public bool LlegadaEstimada { get; set; }
    // Nulo en un itinerario directo de un solo tramo.
    public TransbordoDto? Transbordo { get; set; }
    public List<TramoItinerarioDto> Tramos { get; set; } = [];
}

public class TramoItinerarioDto
{
    public int Orden { get; set; }
    public string ServicioId { get; set; } = string.Empty;
    public string TramoId { get; set; } = string.Empty;
    public ParadaDto Origen { get; set; } = new();
    public ParadaDto Destino { get; set; } = new();
    public DateTime Salida { get; set; }
    public DateTime Llegada { get; set; }
    public decimal Importe { get; set; }
    // FIN-017 S5/S6: el importe o la hora no están publicados; los calculó el equipo (los clientes lo rotulan «estimado»/«estimada»).
    public bool PrecioEstimado { get; set; }
    public bool SalidaEstimada { get; set; }
    public bool LlegadaEstimada { get; set; }
    public PoliticaAsiento PoliticaAsiento { get; set; }
    // FIN-048: solo aparece cuando es verdadero; las respuestas sentadas no cambian.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Parado { get; set; }
    // FIN-048: solo en la búsqueda pública y solo cuando no quedan asientos (o cupo) para el tramo.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DisponibilidadTramo? Disponibilidad { get; set; }
}

// soloParados | completo (camelCase en JSON). La ausencia del campo significa que quedan asientos o cupo.
public enum DisponibilidadTramo
{
    SoloParados,
    Completo
}

public class TransbordoDto
{
    public ParadaDto Parada { get; set; } = new();
    public int Minutos { get; set; }
}
