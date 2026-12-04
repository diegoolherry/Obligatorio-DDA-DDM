using API_Berruti.Models.Operational;

namespace API_Berruti.Repositories.Operational;

public interface IComprasPasajeroRepository
{
    /// <summary>Compras y tickets del pasajero activo con ese identificador público. Lanza UnauthorizedAccessException si no lo es.</summary>
    Task<ComprasPasajeroLectura> ListarDePasajeroAsync(string identificadorPublico, CancellationToken cancellationToken = default);
}
