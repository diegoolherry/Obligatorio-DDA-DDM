using API_Berruti.DTOs.Operational;
using API_Berruti.Repositories.Operational;

namespace API_Berruti.Services.Operational;

public interface IIntentosCompraService
{
    Task<CreacionIntento> CrearAsync(string identificadorPublico, IniciarIntentoCompraRequestDto solicitud, CancellationToken cancellationToken = default);
    Task<IniciarIntentoCompraResponseDto> ConsultarAsync(string identificadorPublico, string intentoId, CancellationToken cancellationToken = default);
    Task<bool> CancelarAsync(string identificadorPublico, string intentoId, CancellationToken cancellationToken = default) => Task.FromResult(false);
}
