namespace API_Berruti.Services.Operational;

/// <summary>La venta no se hizo por un conflicto esperado (409). Codigo lo identifica para el cliente.</summary>
public abstract class VentaRechazadaException(string codigo, string mensaje) : Exception(mensaje)
{
    public string Codigo { get; } = codigo;
}

public sealed class ClaveVentaReutilizadaException()
    : VentaRechazadaException("claveReutilizada", "La clave de la venta ya se usó con otro contenido.");

public sealed class ServicioYaSalioException()
    : VentaRechazadaException("servicioYaSalio", "El servicio ya salió; no se puede vender.")
{
    /// <summary>Texto con el que responde la compra web.</summary>
    public const string MensajeCompra = "El servicio ya salió; no se puede comprar.";
}

public sealed class VentaConcurrenteException()
    : VentaRechazadaException("ventaConcurrente", "Otra operación estaba usando los mismos datos. Reintentá con la misma clave.");

public sealed class ImporteCambiadoException(decimal importeActual)
    : VentaRechazadaException("importeCambiado", "El importe cambió. Confirmá el importe nuevo antes de cobrar.")
{
    public decimal ImporteActual { get; } = importeActual;
}
