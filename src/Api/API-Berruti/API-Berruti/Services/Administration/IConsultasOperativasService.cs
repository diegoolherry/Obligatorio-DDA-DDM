using API_Berruti.DTOs.Administration;

namespace API_Berruti.Services.Administration;

public interface IConsultasOperativasService
{
    Task<IReadOnlyList<PagoConsultaAdministrativaDto>> ListarPagosAsync(CancellationToken cancellationToken);
}
