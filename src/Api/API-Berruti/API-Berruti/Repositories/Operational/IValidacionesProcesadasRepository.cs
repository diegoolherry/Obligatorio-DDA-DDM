namespace API_Berruti.Repositories.Operational;

// Resultado de ejecutar una validación bajo una clave de idempotencia. Repetida: la clave ya estaba procesada y
// RespuestaJson es la guardada (sin ningún efecto nuevo). CobradorId es el del cobrador que la procesó primero.
public sealed record ValidacionProcesada(bool Repetida, string CobradorId, string RespuestaJson);

// MVP-006 L18: validaciones ya procesadas, por clave de idempotencia (idValidacion).
public interface IValidacionesProcesadasRepository
{
    /// <summary>
    /// Ejecuta <paramref name="procesar"/> (el efecto: descuento de un abono o consumo de un ticket, más la respuesta serializada)
    /// y guarda el registro de la clave en UNA transacción: o quedan el efecto y el registro, o ninguno. Dos solicitudes con la
    /// misma clave se serializan en la clave primaria: una sola ejecuta el efecto y la otra recibe la respuesta guardada
    /// (<see cref="ValidacionProcesada.Repetida"/>). Si <paramref name="procesar"/> falla, nada se guarda y la clave puede reintentarse.
    /// </summary>
    Task<ValidacionProcesada> EjecutarAsync(
        string idValidacion,
        string cobradorId,
        DateTime ahoraUtc,
        Func<CancellationToken, Task<string>> procesar,
        CancellationToken cancellationToken = default);
}
