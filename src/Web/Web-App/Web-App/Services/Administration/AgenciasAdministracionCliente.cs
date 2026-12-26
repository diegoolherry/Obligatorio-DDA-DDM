using System.Text.Json;
using Web_App.Models.Administration;
using Web_App.Services.Authentication;

namespace Web_App.Services.Administration;

public sealed class AgenciasAdministracionCliente(ISesionCliente sesion)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<(IReadOnlyList<AgenciaDto>? Datos, string? Error)> ListarAsync()
    {
        var (datos, error) = await EnviarAsync<List<AgenciaDto>>(HttpMethod.Get, "api/administracion/agencias");
        return (datos, error);
    }

    public Task<(AgenciaDto? Datos, string? Error)> CrearAsync(string nombre) =>
        EnviarAsync<AgenciaDto>(HttpMethod.Post, "api/administracion/agencias", new AgenciaEscrituraDto(nombre));

    public Task<(AgenciaDto? Datos, string? Error)> RenombrarAsync(string agenciaId, string nombre) =>
        EnviarAsync<AgenciaDto>(HttpMethod.Put, $"api/administracion/agencias/{Uri.EscapeDataString(agenciaId)}", new AgenciaEscrituraDto(nombre));

    public Task<(VincularAgenciaRespuestaDto? Datos, string? Error)> VincularAsync(string identificadorPublico, string agenciaId) =>
        EnviarAsync<VincularAgenciaRespuestaDto>(HttpMethod.Put,
            $"api/administracion/usuarios/{Uri.EscapeDataString(identificadorPublico)}/agencia", new VincularAgenciaDto(agenciaId));

    private async Task<(T? Datos, string? Error)> EnviarAsync<T>(HttpMethod metodo, string ruta, object? cuerpo = null) where T : class
    {
        var respuesta = await sesion.SolicitarAdministradorAsync(metodo, ruta, cuerpo is null ? null : JsonSerializer.Serialize(cuerpo, Json));
        if (!respuesta.Exito) return (null, respuesta.MotivoApi ?? respuesta.Mensaje);
        try
        {
            var datos = JsonSerializer.Deserialize<T>(respuesta.Contenido ?? "", Json);
            return datos is null ? (null, "La respuesta de la API no tiene el formato esperado.") : (datos, null);
        }
        catch (JsonException) { return (null, "La respuesta de la API no tiene el formato esperado."); }
    }
}
