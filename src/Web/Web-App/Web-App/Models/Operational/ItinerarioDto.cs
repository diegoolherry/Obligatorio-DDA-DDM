namespace Web_App.Models.Operational;

// Copia del contrato público de GET /api/itinerarios (ver docs/reference/api.md). Horas locales de Uruguay.
public class ItinerarioDto
{
    public DateTime Salida { get; set; }
    public DateTime Llegada { get; set; }
    public decimal PrecioTotal { get; set; }
    // FIN-017: marcas de estimación; la UI las rotula con texto («Precio estimado», «Hora estimada»).
    public bool PrecioEstimado { get; set; }
    public bool SalidaEstimada { get; set; }
    public bool LlegadaEstimada { get; set; }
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
    public bool PrecioEstimado { get; set; }
    public bool SalidaEstimada { get; set; }
    public bool LlegadaEstimada { get; set; }
    public PoliticaAsiento PoliticaAsiento { get; set; }
    // FIN-048: el tramo reservado viaja parado; en los sentados el campo no llega.
    public bool Parado { get; set; }
    // FIN-048: solo en la búsqueda y solo cuando no quedan asientos (o cupo).
    public DisponibilidadTramo? Disponibilidad { get; set; }
}

public enum DisponibilidadTramo { SoloParados, Completo }

public class TransbordoDto
{
    public ParadaDto Parada { get; set; } = new();
    public int Minutos { get; set; }
}
