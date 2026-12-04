using System.Text.Json;
using System.Text.Json.Serialization;
using Web_App.Models.Purchase;
using Web_App.Services.Authentication;

namespace Web_App.Services.Purchase;

// Resultado de la consulta: Datos solo existe si la API respondió con un cuerpo válido.
public sealed record ResultadoMisCompras(List<CompraPasajeroDto>? Datos, int? EstadoHttp, string? Error);

// FIN-019: consulta de solo lectura de las compras del pasajero autenticado. Nunca inventa datos:
// un cuerpo ilegible se informa como error, no como una lista vacía.
public class MisComprasCliente(ISesionCliente sesion)
{
    public const string ErrorFormato = "La respuesta de la API no tiene el formato esperado. Reintentá.";
    private static readonly JsonSerializerOptions Json = CrearOpciones();

    public async Task<ResultadoMisCompras> ListarAsync()
    {
        var respuesta = await sesion.SolicitarAutenticadaAsync(HttpMethod.Get, "api/compras");
        if (!respuesta.Exito) return new(null, respuesta.EstadoHttp, respuesta.Mensaje);
        try
        {
            var datos = string.IsNullOrWhiteSpace(respuesta.Contenido)
                ? null
                : JsonSerializer.Deserialize<List<CompraPasajeroDto>>(respuesta.Contenido, Json);
            return datos is null ? new(null, respuesta.EstadoHttp, ErrorFormato) : new(datos, respuesta.EstadoHttp, null);
        }
        catch (JsonException) { return new(null, respuesta.EstadoHttp, ErrorFormato); }
    }

    private static JsonSerializerOptions CrearOpciones()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }
}
