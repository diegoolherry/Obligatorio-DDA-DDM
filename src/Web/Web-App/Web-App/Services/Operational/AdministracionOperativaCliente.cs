using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using Web_App.Models.Operational;
using Web_App.Services.Authentication;

namespace Web_App.Services.Operational;

public class AdministracionOperativaCliente(ISesionCliente sesion)
{
    private static readonly JsonSerializerOptions Json = CrearOpciones();
    public async Task<(IReadOnlyList<ParadaDto> Items, string? Error)> ListarParadasAsync()
    {
        var result = await sesion.SolicitarAdministradorAsync(HttpMethod.Get, "api/administracion/paradas");
        return (!result.Exito || result.Contenido == null) ? ([], result.Mensaje) :
            (JsonSerializer.Deserialize<List<ParadaDto>>(result.Contenido, Json) ?? [], null);
    }
    public async Task<(IReadOnlyList<TramoDto> Items, string? Error)> ListarTramosAsync()
    {
        var result = await sesion.SolicitarAdministradorAsync(HttpMethod.Get, "api/administracion/tramos");
        return (!result.Exito || result.Contenido == null) ? ([], result.Mensaje) :
            (JsonSerializer.Deserialize<List<TramoDto>>(result.Contenido, Json) ?? [], null);
    }
    public async Task<(IReadOnlyList<ServicioDto> Items, string? Error)> ListarServiciosAsync(DateOnly fecha)
    {
        var result = await sesion.SolicitarAdministradorAsync(HttpMethod.Get,
            "api/administracion/servicios?fecha=" + fecha.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        return (!result.Exito || result.Contenido == null) ? ([], result.Mensaje) :
            (JsonSerializer.Deserialize<List<ServicioDto>>(result.Contenido, Json) ?? [], null);
    }
    public async Task<(IReadOnlyList<TarifaDto> Items, string? Error)> ListarTarifasAsync()
    {
        var result = await sesion.SolicitarAdministradorAsync(HttpMethod.Get, "api/administracion/tarifas");
        return (!result.Exito || result.Contenido == null) ? ([], result.Mensaje) :
            (JsonSerializer.Deserialize<List<TarifaDto>>(result.Contenido, Json) ?? [], null);
    }
    public async Task<(IReadOnlyList<VehiculoDto> Items, string? Error)> ListarVehiculosAsync()
    {
        var result = await sesion.SolicitarAdministradorAsync(HttpMethod.Get, "api/administracion/salidas/vehiculos");
        return (!result.Exito || result.Contenido == null) ? ([], Motivo(result)) :
            (Leer<List<VehiculoDto>>(result.Contenido) is { } lista ? (lista, null) : ([], Ilegible));
    }
    public async Task<(IReadOnlyList<SalidaVehiculoDto> Items, string? Error)> ListarSalidasVehiculoAsync(DateOnly fecha)
    {
        var result = await sesion.SolicitarAdministradorAsync(HttpMethod.Get,
            "api/administracion/salidas?fecha=" + fecha.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        return (!result.Exito || result.Contenido == null) ? ([], Motivo(result)) :
            (Leer<List<SalidaVehiculoDto>>(result.Contenido) is { } lista ? (lista, null) : ([], Ilegible));
    }
    // 409/400/404: se muestra el mensaje que devuelve la API (p. ej. el asiento que no entra en el vehículo nuevo).
    public async Task<(SalidaVehiculoDto? Salida, string? Error)> CambiarVehiculoAsync(string salidaId, string vehiculoId)
    {
        var cuerpo = JsonSerializer.Serialize(new CambioVehiculoDto { VehiculoId = vehiculoId }, Json);
        var result = await sesion.SolicitarAdministradorAsync(HttpMethod.Put, $"api/administracion/salidas/{Uri.EscapeDataString(salidaId)}/vehiculo", cuerpo);
        if (!result.Exito) return (null, Motivo(result));
        var salida = string.IsNullOrWhiteSpace(result.Contenido) ? null : Leer<SalidaVehiculoDto>(result.Contenido);
        return salida == null ? (null, Ilegible) : (salida, null);
    }
    // FIN-048: máximo de parados del modelo; vale para todas las salidas que lo usan.
    public async Task<(VehiculoDto? Vehiculo, string? Error)> CambiarMaximoParadosAsync(string vehiculoId, int maximo)
    {
        var result = await sesion.SolicitarAdministradorAsync(HttpMethod.Put,
            $"api/administracion/salidas/vehiculos/{Uri.EscapeDataString(vehiculoId)}/maximo-parados",
            JsonSerializer.Serialize(new { maximoParados = maximo }, Json));
        if (!result.Exito) return (null, Motivo(result));
        var vehiculo = string.IsNullOrWhiteSpace(result.Contenido) ? null : Leer<VehiculoDto>(result.Contenido);
        return vehiculo == null ? (null, Ilegible) : (vehiculo, null);
    }
    private const string Ilegible = "La respuesta de la API no se pudo leer. Recargá para ver el estado actual.";
    private static string Motivo(RespuestaApiAdministracion result) => string.IsNullOrWhiteSpace(result.MotivoApi) ? result.Mensaje : result.MotivoApi;
    private static T? Leer<T>(string contenido)
    {
        try { return JsonSerializer.Deserialize<T>(contenido, Json); }
        catch (JsonException) { return default; }
    }
    public async Task<string?> GuardarParadaAsync(ParadaDto dto) => await EnviarAsync(dto.Id == null ? HttpMethod.Post : HttpMethod.Put,
        "api/administracion/paradas" + (dto.Id == null ? "" : "/" + Uri.EscapeDataString(dto.Id)), dto);
    public async Task<string?> GuardarTramoAsync(TramoDto dto) => await EnviarAsync(dto.Id == null ? HttpMethod.Post : HttpMethod.Put,
        "api/administracion/tramos" + (dto.Id == null ? "" : "/" + Uri.EscapeDataString(dto.Id)), dto);
    public async Task<string?> GuardarServicioAsync(ServicioDto dto) => await EnviarAsync(dto.Id == null ? HttpMethod.Post : HttpMethod.Put,
        "api/administracion/servicios" + (dto.Id == null ? "" : "/" + Uri.EscapeDataString(dto.Id)), dto);
    public async Task<string?> GuardarTarifaAsync(TarifaDto dto) => await EnviarAsync(dto.Id == null ? HttpMethod.Post : HttpMethod.Put,
        "api/administracion/tarifas" + (dto.Id == null ? "" : "/" + Uri.EscapeDataString(dto.Id)), dto);
    public async Task<string?> EliminarAsync(string tipo, string id)
    {
        var result = await sesion.SolicitarAdministradorAsync(HttpMethod.Delete,
            $"api/administracion/{tipo}/{Uri.EscapeDataString(id)}");
        return result.Exito ? null : result.Mensaje;
    }
    private async Task<string?> EnviarAsync(HttpMethod method, string path, object dto)
    {
        var result = await sesion.SolicitarAdministradorAsync(method, path, JsonSerializer.Serialize(dto, Json));
        return result.Exito ? null : result.Mensaje;
    }
    private static JsonSerializerOptions CrearOpciones()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }
}
