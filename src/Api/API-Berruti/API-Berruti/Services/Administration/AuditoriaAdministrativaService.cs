using API_Berruti.DTOs.Administration;
using API_Berruti.Repositories.Administration;

namespace API_Berruti.Services.Administration;

public interface IAuditoriaAdministrativaService
{
    Task<IReadOnlyList<AuditoriaConsultaDto>> ListarAsync(CancellationToken cancellationToken);
}

public sealed class AuditoriaAdministrativaService(IAuditoriaAdministrativaRepository repository) : IAuditoriaAdministrativaService
{
    public async Task<IReadOnlyList<AuditoriaConsultaDto>> ListarAsync(CancellationToken cancellationToken) =>
        (await repository.ListarAsync(cancellationToken))
            .Select(evento => new AuditoriaConsultaDto(
                evento.ActorIdentificadorPublico,
                DateTime.SpecifyKind(evento.FechaUtc, DateTimeKind.Utc),
                evento.Accion,
                evento.Recurso,
                evento.IdentificadorPublicoObjetivo,
                evento.DetalleSeguro))
            .ToList();
}
