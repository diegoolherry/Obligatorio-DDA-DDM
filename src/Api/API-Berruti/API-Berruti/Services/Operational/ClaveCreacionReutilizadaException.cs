namespace API_Berruti.Services.Operational;

public class ClaveCreacionReutilizadaException : InvalidOperationException
{
    public ClaveCreacionReutilizadaException()
        : base("La clave de creación ya se usó con otro itinerario.")
    {
    }
}
