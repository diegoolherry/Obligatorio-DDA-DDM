using System.Text.Json;
using Web_App.Models.Administration;
using Web_App.Services.Authentication;

namespace Web_App.Services.Administration;

public sealed class UsuariosAdministracionCliente(ISesionCliente sesion)
{
    public async Task<(IReadOnlyList<UsuarioDirectorioDto>? Datos, string? Error)> ListarAsync()
    {
        var respuesta = await sesion.SolicitarAdministradorAsync(HttpMethod.Get, "api/administracion/usuarios");
        if (!respuesta.Exito) return (null, respuesta.Mensaje);
        try
        {
            var datos = JsonSerializer.Deserialize<List<UsuarioDirectorioDto>>(respuesta.Contenido ?? "[]", new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return datos is null ? (null, "La respuesta de la API no tiene el formato esperado.") : (datos, null);
        }
        catch (JsonException) { return (null, "La respuesta de la API no tiene el formato esperado."); }
    }
}
