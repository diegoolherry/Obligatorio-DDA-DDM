using System.Text.Json;
using Web_App.Models.Administration;
using Web_App.Services.Authentication;

namespace Web_App.Services.Administration;

public sealed class UsuariosAdministracionCliente(ISesionCliente sesion)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<(IReadOnlyList<UsuarioDirectorioDto>? Datos, string? Error)> ListarAsync()
    {
        var respuesta = await sesion.SolicitarAdministradorAsync(HttpMethod.Get, "api/administracion/usuarios");
        if (!respuesta.Exito) return (null, respuesta.Mensaje);
        try
        {
            var datos = JsonSerializer.Deserialize<List<UsuarioDirectorioDto>>(respuesta.Contenido ?? "[]", Json);
            return datos is null ? (null, "La respuesta de la API no tiene el formato esperado.") : (datos, null);
        }
        catch (JsonException) { return (null, "La respuesta de la API no tiene el formato esperado."); }
    }

    public async Task<(AsignarRolRespuestaDto? Datos, string? Error)> AsignarRolAsync(string identificadorPublico, string rol)
    {
        var cuerpo = JsonSerializer.Serialize(new AsignarRolDto(rol), Json);
        var respuesta = await sesion.SolicitarAdministradorAsync(HttpMethod.Put,
            $"api/administracion/usuarios/{Uri.EscapeDataString(identificadorPublico)}/rol", cuerpo);
        if (!respuesta.Exito) return (null, respuesta.MotivoApi ?? respuesta.Mensaje);
        try
        {
            var datos = JsonSerializer.Deserialize<AsignarRolRespuestaDto>(respuesta.Contenido ?? "", Json);
            return datos is null ? (null, "La respuesta de la API no tiene el formato esperado.") : (datos, null);
        }
        catch (JsonException) { return (null, "La respuesta de la API no tiene el formato esperado."); }
    }
}
