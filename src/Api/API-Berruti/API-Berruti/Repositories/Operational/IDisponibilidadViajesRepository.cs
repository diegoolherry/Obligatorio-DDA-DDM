using API_Berruti.Models.Operational;
using API_Berruti.Services.Operational;

namespace API_Berruti.Repositories.Operational;

public sealed record OcupacionViajes(
    IReadOnlyList<Servicio> Servicios,
    IReadOnlyList<AsientoSalida> Inventario,
    IReadOnlyList<OcupacionAsiento> Asientos,
    IReadOnlyList<(string SalidaId, int Embarque, int Desembarque)> Parados,
    IReadOnlyDictionary<string, int> Maximos,
    IReadOnlyDictionary<string, int> Cupo);

public interface IDisponibilidadViajesRepository
{
    // Una cantidad fija de consultas para todos los servicios pedidos, sin importar cuántos resultados haya.
    Task<OcupacionViajes> LeerAsync(IReadOnlyCollection<string> servicioIds, DateTime ahoraUtc, CancellationToken cancellationToken);
}
