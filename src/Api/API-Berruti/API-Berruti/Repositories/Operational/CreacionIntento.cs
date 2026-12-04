using API_Berruti.DTOs.Operational;

namespace API_Berruti.Repositories.Operational;

// Resultado de crear un intento. Reutilizado indica que la clave de creación del cliente
// ya correspondía a un intento guardado del mismo pasajero y se devolvió ese intento sin crear otro.
public record CreacionIntento(IniciarIntentoCompraResponseDto Intento, bool Reutilizado);
