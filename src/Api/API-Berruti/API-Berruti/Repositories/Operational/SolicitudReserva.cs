namespace API_Berruti.Repositories.Operational;

// Opciones del cliente para crear el intento, validadas por el repositorio bajo el lock de la salida.
// AsientosPorOrden: número de asiento elegido por orden de tramo; los tramos ausentes usan asignación automática.
// ClaveCreacion: clave opcional del cliente; repetirla con la misma selección devuelve el intento guardado.
// AceptaParados: acepta viajar parado donde no quede asiento; vale para la compra completa.
// ExigirSinPartir: la regla de salida, que el repositorio aplica después de cada espera y antes de escribir.
public record SolicitudReserva(IReadOnlyDictionary<int, int> AsientosPorOrden, Guid? ClaveCreacion = null, Action? ExigirSinPartir = null, bool AceptaParados = false);
