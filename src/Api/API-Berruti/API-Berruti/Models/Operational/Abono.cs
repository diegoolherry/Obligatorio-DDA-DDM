namespace API_Berruti.Models.Operational;

// MVP-006: un abono por tramo del itinerario. Todos los de un conjunto nacen con las mismas unidades iniciales y
// descuentan su propio saldo. El par de paradas habilita ambos sentidos (RN-13).
public class Abono
{
    // L6: unidades iniciales entre 1 y 60 (también como CHECK en la base).
    public const int UnidadesMinimas = 1;
    public const int UnidadesMaximas = 60;

    public string Id { get; set; } = Guid.NewGuid().ToString("D");
    public string AsignacionId { get; set; } = string.Empty;
    // Posición del tramo dentro del itinerario, desde 1.
    public int Orden { get; set; }
    public string ExtremoAId { get; set; } = string.Empty;
    public string ExtremoBId { get; set; } = string.Empty;
    public int Iniciales { get; set; }
    // 0 <= Saldo <= Iniciales (CHECK en la base). El descuento atómico es de MVP-006 T2b.
    public int Saldo { get; set; }
    // 64 hexadecimales aleatorios, como el ticket; es lo único que viaja en el QR.
    public string QrOpaco { get; set; } = string.Empty;
}

// Estado derivado (Vencido y Agotado salen de la fecha y del saldo; no se guardan para no desfasarse del descuento).
public enum EstadoAbono
{
    Activo,
    Agotado,
    Vencido,
    Suspendido
}
