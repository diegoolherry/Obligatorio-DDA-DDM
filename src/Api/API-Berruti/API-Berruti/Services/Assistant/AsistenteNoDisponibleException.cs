namespace API_Berruti.Services.Assistant;

// Cualquier falla del proveedor de IA (cuota, clave, tiempo de espera, respuesta inválida). El mensaje es genérico a propósito.
public sealed class AsistenteNoDisponibleException(string mensaje) : Exception(mensaje) { }
