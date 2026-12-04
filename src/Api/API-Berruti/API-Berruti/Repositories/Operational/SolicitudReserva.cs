namespace API_Berruti.Repositories.Operational;

// Opciones del cliente para crear el intento, validadas por el repositorio bajo el lock de la salida.
// AsientosPorOrden: número de asiento elegido por orden de tramo; los tramos ausentes usan asignación automática.
public record SolicitudReserva(IReadOnlyDictionary<int, int> AsientosPorOrden);
