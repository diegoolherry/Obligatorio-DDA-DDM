using API_Berruti.Models.Administration;

namespace API_Berruti.Repositories.Administration;

/// <summary>Solo una cuenta con rol Vendedor se vincula a una agencia (409).</summary>
public sealed class CuentaNoVendedoraException() : Exception("La cuenta no tiene el rol Vendedor.");

/// <summary>Otra agencia ya usa ese nombre (409).</summary>
public sealed class AgenciaNombreRepetidoException() : Exception("Ya existe una agencia con ese nombre.");

public sealed record VinculoAgenciaRegistro(string IdentificadorPublico, string Correo, string AgenciaId, bool CambioRealizado);

public interface IAgenciasRepository
{
    Task<IReadOnlyList<Agencia>> ListarAsync(CancellationToken cancellationToken);
    Task<Agencia> CrearAsync(string nombre, string actorIdentificadorPublico, DateTime ahoraUtc, CancellationToken cancellationToken);
    Task<Agencia> RenombrarAsync(string agenciaId, string nombre, string actorIdentificadorPublico, DateTime ahoraUtc, CancellationToken cancellationToken);
    Task<VinculoAgenciaRegistro> VincularAsync(string identificadorPublico, string agenciaId, string actorIdentificadorPublico, DateTime ahoraUtc, CancellationToken cancellationToken);
}
