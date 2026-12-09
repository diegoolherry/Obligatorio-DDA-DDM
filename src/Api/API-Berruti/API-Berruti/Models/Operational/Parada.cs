namespace API_Berruti.Models.Operational;

public class Parada
{
    public string Id { get; set; } = Guid.NewGuid().ToString("D");
    public string Nombre { get; set; } = string.Empty;
    // FIN-021: ubicación elegida en el mapa; null solo en paradas previas a la migración.
    public decimal? Latitud { get; set; }
    public decimal? Longitud { get; set; }
}
