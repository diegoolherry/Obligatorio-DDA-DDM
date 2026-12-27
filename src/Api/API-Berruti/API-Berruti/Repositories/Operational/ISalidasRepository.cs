using API_Berruti.Models.Operational;
using API_Berruti.Services.Vehiculos;

namespace API_Berruti.Repositories.Operational;

public interface ISalidasRepository
{
    Task<List<Vehiculo>> ListarVehiculosAsync();
    Task<Vehiculo?> BuscarVehiculoAsync(string id);
    Task<List<Salida>> ListarPorFechaAsync(DateOnly fecha);
    // Bloquea la salida, calcula el cambio con «planificar(asientosActuales, asientosUsados)» y lo aplica en una transacción.
    // KeyNotFoundException si la salida no existe.
    Task<Salida> ReasignarVehiculoAsync(string salidaId, Vehiculo nuevo, Func<IReadOnlyList<int>, IReadOnlyList<int>, CambioInventario> planificar);
    // FIN-048: cambia el máximo de parados del modelo y lo audita en la misma transacción. KeyNotFoundException si no existe.
    Task<Vehiculo> CambiarMaximoParadosAsync(string vehiculoId, int maximo, string actorIdentificadorPublico, DateTime fechaUtc);
}
