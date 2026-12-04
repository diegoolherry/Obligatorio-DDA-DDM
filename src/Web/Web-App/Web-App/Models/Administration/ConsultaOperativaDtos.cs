namespace Web_App.Models.Administration;

public sealed record PagoAdministrativoDto(
    string PasajeroIdentificadorPublico,
    decimal ImporteEsperado,
    decimal ImportePagado,
    string Moneda,
    string Estado,
    DateTime CreadoUtc,
    DateTime ActualizadoUtc,
    DateTime? UltimaVerificacionUtc,
    DateTime? DevolucionSolicitadaUtc,
    DateTime? DevolucionConfirmadaUtc);
