using System.Text.Json.Serialization;
using System.ComponentModel.DataAnnotations;

namespace API_Berruti.DTOs.Operational;

public sealed class ValidarTicketRequestDto
{
    // Contenido del QR tal como lo leyó la cámara. Sin MaxLength: un QR ajeno y largo debe responder «código inexistente», no 400.
    [Required(ErrorMessage = "El código es obligatorio.")]
    public string QrOpaco { get; set; } = string.Empty;

    // Servicio del tramo que el cobrador eligió (los de GET /api/ubicacion/cobrador/servicios).
    [Required(ErrorMessage = "El tramo es obligatorio.")]
    [StringLength(36, ErrorMessage = "El tramo no es válido.")]
    public string ServicioId { get; set; } = string.Empty;

    // MVP-006 L18: clave de idempotencia opcional (UUID `xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx`). El cliente la genera una vez por
    // escaneo y la reutiliza al reintentar: el mismo cobrador recibe la respuesta guardada sin nuevo efecto; otro cobrador, 409.
    // Sin ella el comportamiento es el de siempre. El formato se valida en el servicio (400 si no es un UUID).
    public string? IdValidacion { get; set; }
}

// valido | yaUtilizado | vencido | tramoIncorrecto | codigoInexistente | anuladoPorDevolucion (camelCase en JSON).
// FIN-013: anuladoPorDevolucion = el pago de la compra del ticket fue devuelto; el ticket no se consume.
public enum ResultadoValidacion
{
    Valido,
    YaUtilizado,
    Vencido,
    TramoIncorrecto,
    CodigoInexistente,
    AnuladoPorDevolucion
}

// Datos del tramo del ticket para mostrar al cobrador; sin QR, pasajero ni IDs de usuario.
public sealed class TicketValidadoDto
{
    public string TicketId { get; set; } = string.Empty;
    public string ServicioId { get; set; } = string.Empty;
    public string TramoId { get; set; } = string.Empty;
    public string OrigenNombre { get; set; } = string.Empty;
    public string DestinoNombre { get; set; } = string.Empty;
    public DateTime Salida { get; set; }
    public DateTime Llegada { get; set; }
    // FIN-048: solo aparece cuando es verdadero; las respuestas sentadas no cambian.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Parado { get; set; }
}

// MVP-006: qué tipo de código era. «ticket» también cuando el código no existe (el cobrador no puede saberlo).
public enum TipoCodigoValidado
{
    Ticket,
    Abono
}

// Resultado de un abono: sinSaldo (agotado), suspendido, vencido (mes terminado o reemplazado por una renovación) y
// noVigente (su mes calendario todavía no comenzó; L15: «Todavía no vigente», con vigenteDesde para mostrarlo).
public enum ResultadoValidacionAbono
{
    Valido,
    SinSaldo,
    Vencido,
    NoVigente,
    Suspendido,
    TramoIncorrecto
}

// Datos del abono escaneado; sin QR, pasajero ni IDs de usuario. Origen y destino son el par de paradas del abono
// (sentido de la asignación; sirve en ambos sentidos, RN-13). Con «valido», Saldo ya descuenta este escaneo («17 de 20»).
public sealed class AbonoValidadoDto
{
    public ResultadoValidacionAbono Resultado { get; set; }
    public string AbonoId { get; set; } = string.Empty;
    public int Orden { get; set; }
    public string OrigenNombre { get; set; } = string.Empty;
    public string DestinoNombre { get; set; } = string.Empty;
    public int Iniciales { get; set; }
    public int Saldo { get; set; }
    // Mes calendario del abono, fechas locales de Uruguay.
    public DateOnly VigenteDesde { get; set; }
    public DateOnly VigenteHasta { get; set; }
}

public sealed class ResultadoValidacionTicketDto
{
    // «ticket» (o código inexistente) o «abono». Aditivo: los campos de ticket no cambian.
    public TipoCodigoValidado Tipo { get; set; } = TipoCodigoValidado.Ticket;
    // Con «ticket»: siempre presente. Con «abono»: nulo; el resultado va en Abono.Resultado.
    public ResultadoValidacion? Resultado { get; set; }
    // Nulo con «codigoInexistente» y con «abono».
    public TicketValidadoDto? Ticket { get; set; }
    // «valido»: hora UTC en que se consumió. «yaUtilizado»: hora UTC del primer uso. Nulo en los demás y con «abono».
    public DateTime? UsadoUtc { get; set; }
    // Solo con tipo «abono».
    public AbonoValidadoDto? Abono { get; set; }
}
