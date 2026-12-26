using System.ComponentModel.DataAnnotations;
using System.Net.Http.Json;
using System.Text.Json;
using Web_App.Models.Authentication;

namespace Web_App.Services.Authentication;

// FIN-044: pedido de recuperación y cambio de contraseña, anónimos. No guarda ni registra el token.
public class RecuperacionCliente(IHttpClientFactory factory, IConfiguration configuration)
{
    private int _ocupada;
    private const int LimiteMensaje = 300;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] MensajesValidacion =
    [
        "El correo es obligatorio.", "El correo no es válido.", "El token es obligatorio.",
        "La contraseña es obligatoria.", "La contraseña debe tener entre 8 y 255 caracteres."
    ];

    public Task<ResultadoAutenticacion> SolicitarAsync(SolicitudRecuperacionDto solicitud) =>
        EnviarAsync("recuperacion", solicitud, 202,
            "Se agotó el tiempo de espera. No sabemos si el pedido llegó: esperá un minuto y volvé a intentarlo.");

    public Task<ResultadoAutenticacion> RestablecerAsync(SolicitudRestablecimientoDto solicitud) =>
        EnviarAsync("restablecimiento", solicitud, 204,
            "Se agotó el tiempo de espera. No sabemos si la contraseña se cambió: probá ingresar con la nueva y, si no funciona, pedí un enlace nuevo.");

    private async Task<ResultadoAutenticacion> EnviarAsync(string operacion, object solicitud, int esperado, string tiempoAgotado)
    {
        if (Interlocked.CompareExchange(ref _ocupada, 1, 0) != 0)
            return Error(null, "ocupado", "Hay una solicitud en curso.");
        try
        {
            if (!SesionCliente.TryBaseUrl(configuration["Api:BaseUrl"], out var baseUrl))
                return Error(null, "configuracion", "Configure Api:BaseUrl (Api__BaseUrl) con una URL HTTPS válida, sin credenciales, query ni fragmento.");
            var errores = new List<ValidationResult>();
            if (!Validator.TryValidateObject(solicitud, new ValidationContext(solicitud), errores, true))
                return Error(null, "validacion", string.Join(" ", errores.Select(e => e.ErrorMessage)));

            using var client = factory.CreateClient("Autenticacion");
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUrl!, "api/autenticacion/" + operacion))
            {
                Content = JsonContent.Create(solicitud, solicitud.GetType(), options: Json)
            };
            using var response = await client.SendAsync(request);
            int status = (int)response.StatusCode;
            if (status == 204 && esperado == 204)
                return new(true, status, "contrasenaCambiada", "Tu contraseña se cambió.");
            string body = await response.Content.ReadAsStringAsync();
            try
            {
                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;
                if (status == 202 && esperado == 202)
                    return Texto(root, "mensaje") is { } recibido
                        ? new(true, status, "pedidoRecibido", recibido) : Invalida(status);
                string? codigo = Texto(root, "codigo"), mensaje = Texto(root, "mensaje");
                if (status == 503 && codigo == "recuperacionNoDisponible" && mensaje != null) return Error(status, codigo, mensaje);
                if (status >= 500) return NoDisponible(status);
                if (status == 400 && esperado == 204 && codigo == "enlaceInvalido" && mensaje != null) return Error(status, codigo, mensaje);
                if (status == 400 && ValidacionReconocida(root) is { } validacion) return Error(status, "validacion", validacion);
                return Invalida(status);
            }
            catch (JsonException)
            {
                return status >= 500 ? NoDisponible(status) : Invalida(status);
            }
        }
        catch (HttpRequestException) { return Error(null, "red", "No se pudo contactar con la API. Revisá la conexión y reintentá."); }
        catch (OperationCanceledException) { return Error(null, "tiempoAgotado", tiempoAgotado); }
        finally { Interlocked.Exchange(ref _ocupada, 0); }
    }

    private static string? Texto(JsonElement root, string nombre)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(nombre, out var valor) || valor.ValueKind != JsonValueKind.String) return null;
        var texto = valor.GetString()!.Trim();
        return texto.Length == 0 ? null : texto[..Math.Min(texto.Length, LimiteMensaje)];
    }

    private static string? ValidacionReconocida(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("errors", out var errors) || errors.ValueKind != JsonValueKind.Object) return null;
        var messages = new List<string>();
        foreach (var field in errors.EnumerateObject())
        {
            if (field.Value.ValueKind != JsonValueKind.Array) return null;
            foreach (var item in field.Value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || !MensajesValidacion.Contains(item.GetString())) return null;
                messages.Add(item.GetString()!);
            }
        }
        return messages.Count == 0 ? null : string.Join(" ", messages.Distinct());
    }

    private static ResultadoAutenticacion Invalida(int status) => Error(status, "respuestaInvalida", "La respuesta del servicio no es válida.");
    private static ResultadoAutenticacion NoDisponible(int status) => Error(status, "servidor", "El servicio no está disponible. Reintentá más tarde.");
    private static ResultadoAutenticacion Error(int? status, string codigo, string mensaje) => new(false, status, codigo, mensaje);
}
