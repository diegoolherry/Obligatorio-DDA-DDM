using System.Text.Json;
using System.Text.Json.Serialization;
using Web_App.Models.Administration;
using Web_App.Models.Operational;
using Web_App.Services.Authentication;

namespace Web_App.Services.Operational;

public sealed class MostradorCliente(ISesionCliente sesion)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) } };

    public async Task<ResultadoVenta> VenderAsync(SolicitudVentaMostradorDto solicitud)
    {
        var respuesta = await sesion.SolicitarAutenticadaAsync(HttpMethod.Post, "api/mostrador/ventas", JsonSerializer.Serialize(solicitud, Json));
        if (!respuesta.Exito)
            return new(null, respuesta.EstadoHttp, respuesta.Codigo, respuesta.MotivoApi, respuesta.ImporteActual, respuesta.TramosParados);
        var venta = Leer(respuesta.Contenido);
        return new(venta?.Tickets.Count == solicitud.Tramos.Count ? venta : null, respuesta.EstadoHttp);
    }

    public static bool EsNumeroDeVenta(string numero) => System.Text.RegularExpressions.Regex.IsMatch(numero, "^CO-[0-9]{1,9}$");

    public async Task<(VentaMostradorDto? Venta, string? Error)> ConsultarVentaAsync(string numero)
    {
        if (!EsNumeroDeVenta(numero)) return (null, "Escribí el número como figura en el ticket, por ejemplo CO-12.");
        var respuesta = await sesion.SolicitarAutenticadaAsync(HttpMethod.Get, "api/mostrador/ventas/" + numero);
        if (!respuesta.Exito)
            return (null, respuesta.EstadoHttp == 404 ? "No encontramos una venta de mostrador con ese número."
                : respuesta.MotivoApi ?? respuesta.Mensaje);
        var venta = Leer(respuesta.Contenido);
        return venta is null ? (null, "La respuesta de la API no tiene el formato esperado.") : (venta, null);
    }

    // Nada se da por vendido sin número, agencia y un QR propio por ticket.
    private static VentaMostradorDto? Leer(string? contenido)
    {
        try
        {
            var venta = JsonSerializer.Deserialize<VentaMostradorDto>(contenido ?? "", Json);
            return venta is { Agencia: not null, Tickets.Count: > 0 } && EsNumeroDeVenta(venta.VentaId)
                && venta.Tickets.All(t => t is not null && !string.IsNullOrWhiteSpace(t.TicketId) && !string.IsNullOrWhiteSpace(t.QrOpaco))
                && venta.Tickets.Select(t => t.QrOpaco).Distinct(StringComparer.Ordinal).Count() == venta.Tickets.Count
                ? venta : null;
        }
        catch (JsonException) { return null; }
    }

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
