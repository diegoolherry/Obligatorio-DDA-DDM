using API_Berruti.Models.Operational;

namespace API_Berruti.Repositories.Administration;

public sealed record PagoAdministrativoRegistro(
    string PasajeroIdentificadorPublico,
    decimal ImporteEsperado,
    decimal ImportePagado,
    string Moneda,
    EstadoPago Estado,
    DateTime CreadoUtc,
    DateTime ActualizadoUtc,
    DateTime? UltimaVerificacionUtc,
    DateTime? DevolucionSolicitadaUtc,
    DateTime? DevolucionConfirmadaUtc);

public interface IConsultasOperativasRepository
{
    Task<IReadOnlyList<PagoAdministrativoRegistro>> ListarPagosAsync(CancellationToken cancellationToken);
}
