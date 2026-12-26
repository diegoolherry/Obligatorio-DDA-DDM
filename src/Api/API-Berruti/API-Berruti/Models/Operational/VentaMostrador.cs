namespace API_Berruti.Models.Operational;

public enum MedioPagoMostrador { Efectivo }

// FIN-045-02: quién vendió, en qué agencia y cómo se cobró una compra de mostrador. La fecha y el importe están en compra.
public class VentaMostrador
{
    public string CompraId { get; set; } = string.Empty;
    public string VendedorId { get; set; } = string.Empty;
    public string AgenciaId { get; set; } = string.Empty;
    public MedioPagoMostrador MedioPago { get; set; } = MedioPagoMostrador.Efectivo;
    // Clave de idempotencia del cliente, única por vendedor, y huella del contenido vendido con ella.
    public Guid ClaveVenta { get; set; }
    public string Huella { get; set; } = string.Empty;
    // Opcionales y en texto libre (D12): solo los ve la agencia de la venta y la administración.
    public string? NombrePasajero { get; set; }
    public string? ContactoPasajero { get; set; }
}
