using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace API_Berruti.Services.Assistant;

public class OpenRouterService : IOpenRouterService
{
    private const string Generico = "El proveedor de IA no está disponible.";
    private readonly HttpClient _http;
    private readonly ParametrosOpenRouter _parametros;
    private readonly ILogger<OpenRouterService> _logger;

    public OpenRouterService(HttpClient http, ParametrosOpenRouter parametros, ILogger<OpenRouterService>? logger = null)
    {
        _http = http;
        _parametros = parametros;
        _logger = logger ?? NullLogger<OpenRouterService>.Instance;
        _http.Timeout = TimeSpan.FromSeconds(parametros.TimeoutSegundos);
    }

    public async Task<string> ResponderAsync(IReadOnlyList<MensajeModelo> mensajes, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_parametros.ApiKey)) throw NoDisponible("falta OpenRouter:ApiKey");

        var cuerpo = new PedidoProveedor
        {
            Model = _parametros.Modelo,
            // Ruteo de OpenRouter: si el primero falla (p. ej. 429 del proveedor), prueba los siguientes. Todos son gratuitos.
            Models = new[] { _parametros.Modelo }.Concat(_parametros.Alternativos).Distinct(StringComparer.Ordinal).ToList(),
            // Los modelos gratuitos actuales razonan antes de contestar y superan la espera; se pide la respuesta directa.
            Reasoning = new RazonamientoProveedor { Enabled = false },
            Messages = mensajes.Select(m => new MensajeProveedor { Role = m.Rol, Content = m.Contenido }).ToList()
        };
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(_parametros.BaseUrl, "chat/completions"))
        {
            Content = JsonContent.Create(cuerpo)
        };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _parametros.ApiKey);

        try
        {
            using var respuesta = await _http.SendAsync(pedido, cancellationToken);
            if (!respuesta.IsSuccessStatusCode) throw NoDisponible($"estado HTTP {(int)respuesta.StatusCode}");
            var texto = await respuesta.Content.ReadAsStringAsync(cancellationToken);
            using var json = JsonDocument.Parse(texto);
            var contenido = LeerContenido(json.RootElement);
            if (string.IsNullOrWhiteSpace(contenido)) throw NoDisponible("respuesta sin contenido");
            return contenido;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (AsistenteNoDisponibleException)
        {
            throw;
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException)
        {
            // Tiempo de espera, red o JSON inválido: sin detalles internos hacia afuera.
            throw NoDisponible(error is OperationCanceledException ? $"sin respuesta en {_parametros.TimeoutSegundos} s" : error.GetType().Name);
        }
    }

    // Solo el motivo y el modelo van al log: nunca la clave ni el texto del pasajero.
    private AsistenteNoDisponibleException NoDisponible(string motivo)
    {
        _logger.LogWarning("Asistente no disponible ({Modelo}): {Motivo}", _parametros.Modelo, motivo);
        return new AsistenteNoDisponibleException(Generico);
    }

    private static string? LeerContenido(JsonElement raiz)
    {
        if (raiz.ValueKind != JsonValueKind.Object || !raiz.TryGetProperty("choices", out var choices)
            || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0) return null;
        var primera = choices[0];
        if (primera.ValueKind != JsonValueKind.Object || !primera.TryGetProperty("message", out var mensaje)
            || mensaje.ValueKind != JsonValueKind.Object || !mensaje.TryGetProperty("content", out var contenido)
            || contenido.ValueKind != JsonValueKind.String) return null;
        return contenido.GetString();
    }

    // Formato del proveedor: separado de los DTO propios de la API.
    private sealed class PedidoProveedor
    {
        [JsonPropertyName("model")] public string Model { get; set; } = string.Empty;
        [JsonPropertyName("models")] public List<string> Models { get; set; } = [];
        [JsonPropertyName("messages")] public List<MensajeProveedor> Messages { get; set; } = [];
        [JsonPropertyName("reasoning")] public RazonamientoProveedor? Reasoning { get; set; }
    }

    private sealed class RazonamientoProveedor
    {
        [JsonPropertyName("enabled")] public bool Enabled { get; set; }
    }

    private sealed class MensajeProveedor
    {
        [JsonPropertyName("role")] public string Role { get; set; } = string.Empty;
        [JsonPropertyName("content")] public string Content { get; set; } = string.Empty;
    }
}
