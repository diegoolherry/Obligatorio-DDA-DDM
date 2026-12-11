using API_Berruti.DTOs.Administration;

namespace API_Berruti.Services.Administration;

public interface IValidacionesAdministracionService
{
    Task<IReadOnlyList<ValidacionConsultaAdministrativaDto>> ListarAsync(CancellationToken cancellationToken);
}
