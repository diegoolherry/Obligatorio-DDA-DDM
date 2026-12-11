namespace API_Berruti.DTOs.Administration;

public sealed record AuditoriaConsultaDto(
    string ActorIdentificadorPublico,
    DateTime FechaUtc,
    string Accion,
    string Recurso,
    string IdentificadorPublicoObjetivo,
    string DetalleSeguro);
