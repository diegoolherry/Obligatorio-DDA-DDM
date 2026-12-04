namespace Web_App.Models.Administration;

public sealed record AuditoriaConsultaDto(
    string ActorIdentificadorPublico,
    DateTime FechaUtc,
    string Accion,
    string Recurso,
    string IdentificadorPublicoObjetivo,
    string DetalleSeguro);
