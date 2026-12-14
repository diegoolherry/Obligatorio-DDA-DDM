namespace API_Berruti.Repositories.Operational;

public interface ICancelacionesIntentoRepository
{
    /// <summary>
    /// Vence ahora el hold del intento del pasajero, bajo el lock de <c>intento_compra</c>. Lanza
    /// <see cref="API_Berruti.Services.Operational.CancelacionIntentoNoPermitidaException"/> si el intento tiene una compra
    /// o algún pago que no esté Rechazado (sin monto pagado) o Devuelto. Un hold ya vencido queda igual.
    /// </summary>
    Task ExpirarHoldAsync(string identificadorPublico, string intentoId, CancellationToken cancellationToken = default);
}
