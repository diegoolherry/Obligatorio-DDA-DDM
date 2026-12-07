using System.Text.Json;
using Web_App.Models.Assistant;
using Web_App.Services.Authentication;

namespace Web_App.Services.Assistant;

public enum TipoResultadoAsistente { Exito, Invalida, SesionVencida, NoEncontrada, NoDisponible }

// Mensaje es siempre un texto apto para el pasajero: nunca contiene detalles internos de la API ni del proveedor.
public sealed record ResultadoAsistente(TipoResultadoAsistente Tipo, RespuestaAsistenteDto? Datos, string? Mensaje);

public sealed record MensajeChat(string Rol, string Texto, IReadOnlyList<SugerenciaViajeDto> Sugerencias);

// Cliente scoped: conserva la conversación y los mensajes mientras dure el circuito (sobrevive a la navegación).
public class AsistenteCliente(ISesionCliente sesion)
{
    // El modelo gratuito tarda: la API corta a los 40 s (OpenRouter:TimeoutSegundos) y la Web espera un poco más.
    public static readonly TimeSpan Espera = TimeSpan.FromSeconds(45);

    public const int MinimoPregunta = 2;
    public const int MaximoPregunta = 1000;
    public const string MensajeNoDisponible = "El asistente no está disponible en este momento. Probá más tarde o usá Buscar itinerario.";
    public const string MensajeSesionVencida = "Tu sesión venció, ingresá de nuevo.";
    public const string MensajePreguntaInvalida = "Escribí una pregunta de entre 2 y 1000 caracteres.";
    public const string MensajeNoEncontrada = "No pudimos retomar esa conversación. Empezamos un chat nuevo: volvé a escribir tu pregunta.";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly List<MensajeChat> _mensajes = [];

    public Guid ConversacionId { get; private set; } = Guid.NewGuid();
    public IReadOnlyList<MensajeChat> Mensajes => _mensajes;

    public static bool EsPreguntaValida(string? pregunta) =>
        pregunta?.Trim().Length is >= MinimoPregunta and <= MaximoPregunta;

    public void NuevoChat()
    {
        _mensajes.Clear();
        ConversacionId = Guid.NewGuid();
    }

    public async Task<ResultadoAsistente> EnviarAsync(string? pregunta)
    {
        if (!EsPreguntaValida(pregunta)) return new(TipoResultadoAsistente.Invalida, null, MensajePreguntaInvalida);
        if (!sesion.Estado.Autenticada) return new(TipoResultadoAsistente.SesionVencida, null, MensajeSesionVencida);
        var texto = pregunta!.Trim();
        var cuerpo = JsonSerializer.Serialize(new PreguntaAsistenteDto { ConversacionId = ConversacionId, Pregunta = texto }, Json);
        var respuesta = await sesion.SolicitarAutenticadaAsync(HttpMethod.Post, "api/asistente/enviar", cuerpo, Espera);
        if (!respuesta.Exito) return Fallo(respuesta.EstadoHttp);
        RespuestaAsistenteDto? datos;
        try
        {
            datos = string.IsNullOrWhiteSpace(respuesta.Contenido) ? null : JsonSerializer.Deserialize<RespuestaAsistenteDto>(respuesta.Contenido, Json);
        }
        catch (JsonException) { datos = null; }
        if (datos is null || string.IsNullOrWhiteSpace(datos.Respuesta)) return new(TipoResultadoAsistente.NoDisponible, null, MensajeNoDisponible);
        datos.Sugerencias ??= [];
        if (datos.ConversacionId != Guid.Empty) ConversacionId = datos.ConversacionId;
        _mensajes.Add(new("pasajero", texto, []));
        _mensajes.Add(new("asistente", datos.Respuesta, datos.Sugerencias));
        return new(TipoResultadoAsistente.Exito, datos, null);
    }

    private ResultadoAsistente Fallo(int? estado)
    {
        switch (estado)
        {
            case 400: return new(TipoResultadoAsistente.Invalida, null, MensajePreguntaInvalida);
            case 401: return new(TipoResultadoAsistente.SesionVencida, null, MensajeSesionVencida);
            case 404:
                // La conversación no es utilizable (ajena o inexistente): se empieza otra sin revelar más.
                NuevoChat();
                return new(TipoResultadoAsistente.NoEncontrada, null, MensajeNoEncontrada);
            default: return new(TipoResultadoAsistente.NoDisponible, null, MensajeNoDisponible);
        }
    }
}
