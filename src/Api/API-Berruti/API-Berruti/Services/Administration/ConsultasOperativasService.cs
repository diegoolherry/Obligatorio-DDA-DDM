using API_Berruti.DTOs.Administration;
using API_Berruti.Repositories.Administration;

namespace API_Berruti.Services.Administration;

public sealed class ConsultasOperativasService(IConsultasOperativasRepository repository) : IConsultasOperativasService
{
    public async Task<IReadOnlyList<PagoConsultaAdministrativaDto>> ListarPagosAsync(CancellationToken cancellationToken) =>
        (await repository.ListarPagosAsync(cancellationToken))
            .Select(pago => new PagoConsultaAdministrativaDto(
                pago.PasajeroIdentificadorPublico,
                pago.ImporteEsperado,
                pago.ImportePagado,
                pago.Moneda,
                pago.Estado,
                pago.CreadoUtc,
                pago.ActualizadoUtc,
                pago.UltimaVerificacionUtc,
                pago.DevolucionSolicitadaUtc,
                pago.DevolucionConfirmadaUtc))
            .ToList();

}
