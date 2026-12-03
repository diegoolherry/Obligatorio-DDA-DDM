namespace API_Berruti.Models.Operational;

// MVP-006 L18: una validación del cobrador ya procesada, por clave de idempotencia (idValidacion, UUID en minúsculas).
// Se guarda en la misma transacción que su efecto (descuento de un abono o consumo de un ticket) con la respuesta
// serializada, para devolverla idéntica ante un reintento. Retención: sin limpieza en este corte; las filas se conservan
// (una por escaneo con clave; creada_utc tiene índice para una limpieza futura).
public class ValidacionProcesadaRegistro
{
    public string IdValidacion { get; set; } = string.Empty;
    // Cobrador que la procesó primero (usuario.id). Otro cobrador con la misma clave recibe 409.
    public string CobradorId { get; set; } = string.Empty;
    public DateTime CreadaUtc { get; set; }
    // ResultadoValidacionTicketDto en JSON (camelCase, enums como texto).
    public string RespuestaJson { get; set; } = string.Empty;
}
