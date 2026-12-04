namespace API_Berruti.Services.Operational;

// El asiento elegido por el cliente no existe en la salida o está ocupado en el intervalo del tramo.
public sealed class AsientoSolicitadoNoDisponibleException(int numero)
    : InvalidOperationException($"El asiento {numero} no está disponible para el tramo seleccionado.")
{
    public int Numero { get; } = numero;
}
