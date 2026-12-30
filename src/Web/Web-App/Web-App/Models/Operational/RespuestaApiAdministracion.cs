namespace Web_App.Models.Operational;

public record RespuestaApiAdministracion(bool Exito, int? EstadoHttp, string? Contenido, string Mensaje, string? MotivoApi = null,
    // FIN-048: tramos del 409 «requiereViajarParado»; null en cualquier otra respuesta.
    IReadOnlyList<Web_App.Models.Purchase.TramoParadoDto>? TramosParados = null,
    // FIN-045-03: «codigo» e «importeActual» de un 403 o 409 con cuerpo JSON; null en cualquier otra respuesta.
    string? Codigo = null, decimal? ImporteActual = null);
