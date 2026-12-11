using System.Net;
using System.Text.Json;
using Web_App.Models.Location;
using Web_App.Services.Authentication;

namespace Web_App.Services.Location;

// Cliente anónimo del mapa de inicio (FIN-029): no envía token ni depende de la sesión.
public class MapaPublicoCliente(IHttpClientFactory factory, IConfiguration configuration)
{
    public const string ErrorConexion = "No se pudo conectar con la API. Revisá tu conexión e intentá de nuevo.";
    public const string ErrorServidor = "La API no pudo devolver los viajes en curso. Intentá de nuevo en unos minutos.";
    public const string ErrorConfiguracion = "La URL de la API no está configurada correctamente.";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<(List<ViajeEnCursoDto>? Item, string? Error)> ViajesEnCursoAsync(CancellationToken cancelar = default)
    {
        if (!SesionCliente.TryBaseUrl(configuration["Api:BaseUrl"], out var baseUrl)) return (null, ErrorConfiguracion);
        try
        {
            using var client = factory.CreateClient("Autenticacion");
            using var response = await client.GetAsync(new Uri(baseUrl!, "api/mapa/viajes"), cancelar);
            if (!response.IsSuccessStatusCode) return (null, ErrorServidor);
            var body = await response.Content.ReadAsStringAsync(cancelar);
            var item = JsonSerializer.Deserialize<List<ViajeEnCursoDto>>(body, Json);
            return item is null ? (null, ErrorServidor) : (item, null);
        }
        catch (HttpRequestException) { return (null, ErrorConexion); }
        catch (TaskCanceledException) when (!cancelar.IsCancellationRequested) { return (null, ErrorConexion); }
        catch (JsonException) { return (null, ErrorServidor); }
    }
}
