namespace API_Berruti.Models.Operational;

public enum TipoCorreoSaliente { Compra, Devolucion }

// FIN-043: el envío es simulado; no hay proveedor que cambie el estado.
public enum EstadoCorreoSaliente { Simulado }

// FIN-043: correo registrado en la misma transacción que la compra o la devolución; único por tipo y pago.
public class CorreoSaliente
{
    public long Id { get; set; }
    public TipoCorreoSaliente Tipo { get; set; }
    public string PagoId { get; set; } = string.Empty;
    public string Destinatario { get; set; } = string.Empty;
    public string Asunto { get; set; } = string.Empty;
    public string Cuerpo { get; set; } = string.Empty;
    public EstadoCorreoSaliente Estado { get; set; } = EstadoCorreoSaliente.Simulado;
    public DateTime CreadoUtc { get; set; }
}
