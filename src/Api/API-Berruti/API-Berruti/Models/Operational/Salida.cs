namespace API_Berruti.Models.Operational;

public class Salida
{
    public string Id { get; set; } = string.Empty;
    public DateOnly Fecha { get; set; }
    // FIN-002: vehículo que determina los asientos de la salida; nulo en filas anteriores a FIN-002.
    public string? VehiculoId { get; set; }
    // FIN-017 T4: salida del catálogo que la generó; con Fecha es única (una salida por salida del catálogo y día). Nulo para SA-1 de la demo.
    public string? SalidaCatalogoId { get; set; }
}
