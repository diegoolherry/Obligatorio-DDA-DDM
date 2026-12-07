using API_Berruti.DTOs.Assistant;

namespace API_Berruti.Services.Assistant;

public interface IAsistenteService
{
    // ArgumentException: conversación vacía o pregunta corta. KeyNotFoundException: conversación ajena.
    // AsistenteNoDisponibleException: falla del proveedor de IA (no se guarda nada).
    Task<RespuestaAsistenteDto> EnviarAsync(string pasajeroId, PreguntaAsistenteDto pregunta, CancellationToken cancellationToken = default);
    // KeyNotFoundException si la conversación no existe o es de otro pasajero.
    Task<IReadOnlyList<MensajeAsistenteDto>> HistorialAsync(string pasajeroId, Guid conversacionId, CancellationToken cancellationToken = default);
}
