using System.Text.Json.Serialization;
using API_Berruti.Models.Operational;

namespace API_Berruti.DTOs.Operational;

public sealed class PagoResponseDto
{
    public string PagoId { get; set; } = string.Empty;
    public string IntentoId { get; set; } = string.Empty;
    public EstadoPago Estado { get; set; }
    public decimal Importe { get; set; }
    public string Moneda { get; set; } = "UYU";
    public string? CheckoutUrl { get; set; }
    public DateTime HoldVenceEn { get; set; }

    /// <summary>
    /// FIN-047: el viaje de este pago pendiente ya salió y por eso no lleva checkout. Solo se envía cuando es true.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ServicioSalido { get; set; }
}
