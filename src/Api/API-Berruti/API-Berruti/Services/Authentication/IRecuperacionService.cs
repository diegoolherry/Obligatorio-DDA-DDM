using API_Berruti.DTOs.Authentication;

namespace API_Berruti.Services.Authentication;

public interface IRecuperacionService
{
    // No devuelve nada a propósito: el llamador responde igual exista o no la cuenta.
    Task SolicitarAsync(SolicitudRecuperacionDto solicitud);
    // false: el enlace no es válido.
    Task<bool> RestablecerAsync(SolicitudRestablecimientoDto solicitud);
}
