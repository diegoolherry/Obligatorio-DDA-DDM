namespace API_Berruti.Models.Operational;

public class TramoIntentoCompra
{
    public string IntentoId { get; set; } = string.Empty;
    public int Orden { get; set; }
    public string ServicioId { get; set; } = string.Empty;
    public string TramoId { get; set; } = string.Empty;
    public string OrigenId { get; set; } = string.Empty;
    public string OrigenNombre { get; set; } = string.Empty;
    public string DestinoId { get; set; } = string.Empty;
    public string DestinoNombre { get; set; } = string.Empty;
    public DateTime Salida { get; set; }
    public DateTime Llegada { get; set; }
    public decimal Importe { get; set; }
    public PoliticaAsiento PoliticaAsiento { get; set; }
    public int? NumeroAsiento { get; set; }
    public string? SalidaId { get; set; }
    public int? OrdenEmbarque { get; set; }
    public int? OrdenDesembarque { get; set; }
    // FIN-048: lugar parado (sin asiento, con su salida e intervalo). Es una clase explícita, no la ausencia de asiento.
    public bool Parado { get; set; }
    // Límite vigente al reservar: el máximo de parados del modelo (parado) o la capacidad del servicio (sin asientos
    // numerados). Nulo en tramos sentados y en los guardados antes de FIN-048.
    public int? LimiteReservado { get; set; }
}
