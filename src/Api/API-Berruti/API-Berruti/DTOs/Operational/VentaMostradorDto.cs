using System.ComponentModel.DataAnnotations;
using API_Berruti.DTOs.Administration;

namespace API_Berruti.DTOs.Operational;

// FIN-045-02. Sin precio, agencia ni vendedor: salen del servidor y de la sesión.
public sealed class SolicitudVentaMostradorDto
{
    // La genera el cliente una vez por venta y la repite al reintentar; es única por vendedor.
    [Required]
    public Guid? ClaveVenta { get; set; }

    [Required]
    [MinLength(1)]
    public List<SeleccionTramoCompraDto> Tramos { get; set; } = [];

    // El total que el vendedor vio y está por cobrar: si la tarifa cambió no se cobra otro sin que lo acepte.
    [Required]
    public decimal? ImporteEsperado { get; set; }

    // Opcionales, texto libre de hasta 100 caracteres una vez recortados.
    public string? Nombre { get; set; }
    public string? Contacto { get; set; }

    // FIN-048: el vendedor avisó que no quedan asientos y el pasajero acepta ir parado.
    public bool? AceptaParados { get; set; }
}

// Lo que necesita el ticket impreso: recorrido, fecha y hora, asiento, importe, agencia, identificadores y QR por tramo.
public class VentaMostradorDto
{
    public string VentaId { get; set; } = string.Empty;
    public DateTime ConfirmadoUtc { get; set; }
    public decimal ImporteTotal { get; set; }
    public string Moneda { get; set; } = string.Empty;
    public string MedioPago { get; set; } = string.Empty;
    public AgenciaDto Agencia { get; set; } = null!;
    public List<TicketEmitidoDto> Tickets { get; set; } = [];
}

// Solo en la consulta de la venta (D12): nombre y contacto no van en otras respuestas.
public sealed class VentaMostradorDetalleDto : VentaMostradorDto
{
    public string? NombrePasajero { get; set; }
    public string? ContactoPasajero { get; set; }
}
