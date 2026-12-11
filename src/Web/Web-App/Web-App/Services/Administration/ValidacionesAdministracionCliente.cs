using System.Text.Json;
using Web_App.Models.Administration;
using Web_App.Services.Authentication;

namespace Web_App.Services.Administration;

public sealed record RespuestaConsultaValidaciones(
    IReadOnlyList<ValidacionConsultaAdministrativaDto>? Datos,
    string? Error);

public sealed class ValidacionesAdministracionCliente(ISesionCliente sesion)
{
    public async Task<RespuestaConsultaValidaciones> ListarAsync()
    {
        var respuesta = await sesion.SolicitarAdministradorAsync(HttpMethod.Get, "api/administracion/validaciones");
        if (!respuesta.Exito) return new(null, respuesta.Mensaje);

        try
        {
            var datos = JsonSerializer.Deserialize<List<ValidacionConsultaAdministrativaDto>>(
                respuesta.Contenido ?? "[]", new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return datos is null
                ? new(null, "La respuesta de la API no tiene el formato esperado.")
                : new(datos, null);
        }
        catch (JsonException)
        {
            return new(null, "La respuesta de la API no tiene el formato esperado.");
        }
    }
}
