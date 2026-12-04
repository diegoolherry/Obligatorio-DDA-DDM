namespace API_Berruti.Services.Operational;

public sealed class ServicioSinPlanoAsientosException() : InvalidOperationException("El servicio no tiene un plano de asientos.") { }
