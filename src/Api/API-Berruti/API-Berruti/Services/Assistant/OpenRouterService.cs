using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace API_Berruti.Services.Assistant;

public class OpenRouterService : IOpenRouterService
{
    private const string Generico = "El proveedor de IA no está disponible.";
    private readonly HttpClient _http;
    private readonly ParametrosOpenRouter _parametros;

    public OpenRouterService(HttpClient http, ParametrosOpenRouter parametros)
    {
        _http = http;
        _parametros = parametros;
        _http.Timeout = TimeSpan.FromSeconds(parametros.TimeoutSegundos);
    }

    public async Task<string> ResponderAsync(IReadOnlyList<MensajeModelo> mensajes, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_parametros.ApiKey)) throw new AsistenteNoDisponibleException(Generico);

        var cuerpo = new PedidoProveedor
        {
            Model = _parametros.Modelo,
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
            if (!respuesta.IsSuccessStatusCode) throw new AsistenteNoDisponibleException(Generico);
            var texto = await respuesta.Content.ReadAsStringAsync(cancellationToken);
            using var json = JsonDocument.Parse(texto);
            var contenido = LeerContenido(json.RootElement);
            if (string.IsNullOrWhiteSpace(contenido)) throw new AsistenteNoDisponibleException(Generico);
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
            throw new AsistenteNoDisponibleException(Generico);
        }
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
        [JsonPropertyName("messages")] public List<MensajeProveedor> Messages { get; set; } = [];
    }

    private sealed class MensajeProveedor
    {
        [JsonPropertyName("role")] public string Role { get; set; } = string.Empty;
        [JsonPropertyName("content")] public string Content { get; set; } = string.Empty;
    }
}
