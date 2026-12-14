namespace API_Berruti.Services.Operational;

public interface ICancelacionesIntentoService
{
    /// <summary>
    /// Cancela el intento del pasajero: cancela en Mercado Pago una orden pendiente sin pagar y vence el hold ahora.
    /// </summary>
    Task CancelarAsync(string identificadorPublico, string intentoId, CancellationToken cancellationToken = default);
}
