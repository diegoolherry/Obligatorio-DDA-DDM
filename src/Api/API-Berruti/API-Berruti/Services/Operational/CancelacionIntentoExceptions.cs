namespace API_Berruti.Services.Operational;

/// <summary>
/// El intento no se puede cancelar: ya tiene una compra, un pago aprobado o en devolución, un monto pagado
/// o un pago todavía en curso. No se modificó ningún dato.
/// </summary>
public sealed class CancelacionIntentoNoPermitidaException(string mensaje) : Exception(mensaje);

/// <summary>
/// Mercado Pago no confirmó la cancelación de la orden pendiente; el hold y el pago quedan como estaban.
/// </summary>
public sealed class CancelacionIntentoNoVerificadaException(string mensaje) : Exception(mensaje);
