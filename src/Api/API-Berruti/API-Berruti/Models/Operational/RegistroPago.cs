namespace API_Berruti.Models.Operational;

public sealed record RegistroPago(Pago Pago, DateTime HoldVenceEn, bool EsNuevo)
{
    /// <summary>Primera salida (hora local) del intento; la informa la consulta del pago actual.</summary>
    public DateTime? Salida { get; init; }
}
