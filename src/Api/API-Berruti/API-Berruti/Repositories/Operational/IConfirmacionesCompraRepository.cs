using API_Berruti.Models.Operational;

namespace API_Berruti.Repositories.Operational;

public sealed record SnapshotConciliacionPago(EstadoPago Estado, DateTime ActualizadoUtc, DateTime HoldVenceUtc);

public interface IConfirmacionesCompraRepository
{
    Task<ResultadoConciliacionPago?> ConsultarAsync(
        string identificadorPublico,
        string intentoId,
        CancellationToken cancellationToken = default);

    Task<ResultadoConciliacionPago> ConciliarAsync(
        string identificadorPublico,
        string pagoId,
        OrdenCheckoutMercadoPago orden,
        CancellationToken cancellationToken = default);

    Task<ResultadoConciliacionPago> ConciliarConSnapshotAsync(
        string identificadorPublico,
        string pagoId,
        OrdenCheckoutMercadoPago orden,
        SnapshotConciliacionPago esperado,
        CancellationToken cancellationToken = default) => ConciliarAsync(identificadorPublico, pagoId, orden, cancellationToken);
}
