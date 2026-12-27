namespace Web_App.Models.Operational;

public record RespuestaApiAdministracion(bool Exito, int? EstadoHttp, string? Contenido, string Mensaje, string? MotivoApi = null,
    // FIN-048: tramos del 409 «requiereViajarParado»; null en cualquier otra respuesta.
    IReadOnlyList<Web_App.Models.Purchase.TramoParadoDto>? TramosParados = null);
