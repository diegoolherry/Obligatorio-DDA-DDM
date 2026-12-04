namespace API_Berruti.Repositories.Administration;

public sealed record ValidacionAdministrativaRegistro(
    string CobradorIdentificadorPublico,
    DateTime CreadaUtc,
    string RespuestaJson);

public interface IValidacionesAdministracionRepository
{
    Task<IReadOnlyList<ValidacionAdministrativaRegistro>> ListarAsync(CancellationToken cancellationToken);
}
