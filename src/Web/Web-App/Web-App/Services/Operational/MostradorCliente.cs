using System.Text.Json;
using Web_App.Models.Administration;
using Web_App.Services.Authentication;

namespace Web_App.Services.Operational;

public sealed class MostradorCliente(ISesionCliente sesion)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<(AgenciaDto? Datos, string? Error)> AgenciaAsync()
    {
        var respuesta = await sesion.SolicitarAutenticadaAsync(HttpMethod.Get, "api/mostrador/agencia");
        if (!respuesta.Exito) return (null, respuesta.MotivoApi ?? respuesta.Mensaje);
        try
        {
            var datos = JsonSerializer.Deserialize<AgenciaDto>(respuesta.Contenido ?? "", Json);
            return datos is null || string.IsNullOrEmpty(datos.Nombre)
                ? (null, "La respuesta de la API no tiene el formato esperado.") : (datos, null);
        }
        catch (JsonException) { return (null, "La respuesta de la API no tiene el formato esperado."); }
    }
}
