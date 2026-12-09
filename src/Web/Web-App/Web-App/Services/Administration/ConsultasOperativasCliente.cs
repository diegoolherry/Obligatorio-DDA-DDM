using System.Text.Json;
using System.Text.Json.Serialization;
using Web_App.Models.Administration;
using Web_App.Services.Authentication;

namespace Web_App.Services.Administration;

public sealed record ResultadoConsulta<T>(T? Datos, string? Error) where T : class;

public sealed class ConsultasOperativasCliente(ISesionCliente sesion)
{
    private const string Base = "api/administracion/consultas-operativas";
    private static readonly JsonSerializerOptions OpcionesJson = CrearOpcionesJson();

    public Task<ResultadoConsulta<List<PagoAdministrativoDto>>> ListarPagosAsync() =>
        EnviarAsync<List<PagoAdministrativoDto>>("pagos");

    private async Task<ResultadoConsulta<T>> EnviarAsync<T>(string recurso) where T : class
    {
        var respuesta = await sesion.SolicitarAdministradorAsync(HttpMethod.Get, $"{Base}/{recurso}");
        if (!respuesta.Exito) return new(null, respuesta.Mensaje);

        try
        {
            var datos = JsonSerializer.Deserialize<T>(respuesta.Contenido ?? "[]", OpcionesJson);
            return datos is null ? new(null, "La respuesta de la API no tiene el formato esperado.") : new(datos, null);
        }
        catch (JsonException)
        {
            return new(null, "La respuesta de la API no tiene el formato esperado.");
        }
    }

    private static JsonSerializerOptions CrearOpcionesJson()
    {
        var opciones = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opciones.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return opciones;
    }
}
