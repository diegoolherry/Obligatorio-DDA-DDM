namespace API_Berruti.Models.Operational;

public sealed record RegistroPago(Pago Pago, DateTime HoldVenceEn, bool EsNuevo)
{
    /// <summary>Primera salida (hora local) del intento; decide si un pago pendiente todavía ofrece su checkout.</summary>
    public DateTime? Salida { get; init; }
}
