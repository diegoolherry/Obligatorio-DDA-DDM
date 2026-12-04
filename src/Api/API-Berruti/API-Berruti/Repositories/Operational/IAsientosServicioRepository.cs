using API_Berruti.Services.Operational;

namespace API_Berruti.Repositories.Operational;

public record PlanoAsientosServicio(
    string ServicioId,
    string SalidaId,
    int OrdenEmbarque,
    int OrdenDesembarque,
    IReadOnlyList<int> Inventario,
    IReadOnlyList<OcupacionAsiento> Ocupaciones);

public interface IAsientosServicioRepository
{
    // Devuelve null si el servicio no existe; lanza ServicioSinPlanoAsientosException si existe sin plano.
    Task<PlanoAsientosServicio?> BuscarPlanoAsync(string servicioId, DateTime ahoraUtc, CancellationToken cancellationToken = default);
}
