using API_Berruti.Models.Operational;

namespace API_Berruti.DTOs.Administration;

public sealed record PagoConsultaAdministrativaDto(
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
