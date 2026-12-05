using System.ComponentModel.DataAnnotations;
using System.Net.Http.Json;
using System.Text.Json;
using Web_App.Models.Authentication;

namespace Web_App.Services.Authentication;

// Alta anónima de pasajero. Nunca guarda token ni sesión: tras el 201 la persona debe ingresar.
public class RegistroCliente(IHttpClientFactory factory, IConfiguration configuration)
{
    private int _ocupada;
    private const int LimiteMensaje = 300;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] MensajesValidacion =
    [
        "El nombre es obligatorio.", "El nombre admite hasta 100 caracteres.",
        "El correo es obligatorio.", "El correo admite hasta 254 caracteres.", "El correo no es válido.",
        "La contraseña es obligatoria.", "La contraseña debe tener entre 8 y 255 caracteres."
    ];

    public async Task<ResultadoAutenticacion> RegistrarAsync(SolicitudRegistroDto solicitud)
    {
        if (Interlocked.CompareExchange(ref _ocupada, 1, 0) != 0)
            return Error(null, "ocupado", "Hay una solicitud en curso.");
        try
        {
            if (!SesionCliente.TryBaseUrl(configuration["Api:BaseUrl"], out var baseUrl))
                return Error(null, "configuracion", "Configure Api:BaseUrl (Api__BaseUrl) con una URL HTTPS válida, sin credenciales, query ni fragmento.");
            var errores = new List<ValidationResult>();
            if (solicitud == null || !Validator.TryValidateObject(solicitud, new ValidationContext(solicitud), errores, true))
                return Error(null, "validacion", string.Join(" ", errores.Select(e => e.ErrorMessage).DefaultIfEmpty("Complete el formulario.")));

            using var client = factory.CreateClient("Autenticacion");
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUrl!, "api/autenticacion/registro"))
            {
                Content = JsonContent.Create(solicitud, options: Json)
            };
            using var response = await client.SendAsync(request);
            int status = (int)response.StatusCode;
            if (status >= 500) return Error(status, "servidor", "El servicio no está disponible. Reintentá más tarde.");
            if (status is not (201 or 400 or 409)) return Error(status, "respuestaInvalida", "La respuesta del servicio no es válida.");
            string body = await response.Content.ReadAsStringAsync();
            try
            {
                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;
                if (status == 201)
                {
                    var dto = root.ValueKind == JsonValueKind.Object ? root.Deserialize<RespuestaRegistroDto>(Json) : null;
                    return dto != null && !string.IsNullOrEmpty(dto.Correo) && string.Equals(dto.Rol, "pasajero", StringComparison.OrdinalIgnoreCase)
                        ? new(true, status, "registroConfirmado", "Cuenta creada. Ya podés ingresar.")
                        : Error(status, "respuestaInvalida", "La respuesta del servicio no es válida.");
                }
                if (status == 409)
                {
                    var rechazo = root.ValueKind == JsonValueKind.Object ? root.Deserialize<RespuestaErrorIngresoDto>(Json) : null;
                    return rechazo is { Codigo: "correoRegistrado" } && !string.IsNullOrWhiteSpace(rechazo.Mensaje)
                        ? Error(status, "correoRegistrado", rechazo.Mensaje.Trim()[..Math.Min(rechazo.Mensaje.Trim().Length, LimiteMensaje)])
                        : Error(status, "respuestaInvalida", "La respuesta del servicio no es válida.");
                }
                string? mensaje = ValidacionReconocida(root);
                return mensaje == null ? Error(status, "respuestaInvalida", "La respuesta de validación no es válida.")
                    : Error(status, "validacion", mensaje);
            }
            catch (JsonException)
            {
                return Error(status, "respuestaInvalida", "La respuesta del servicio no es válida.");
            }
        }
        catch (HttpRequestException) { return Error(null, "red", "No se pudo contactar con la API. Revisá la conexión y reintentá."); }
        catch (OperationCanceledException) { return Error(null, "tiempoAgotado", "Se agotó el tiempo de espera. Reintentá."); }
        finally { Interlocked.Exchange(ref _ocupada, 0); }
    }

    private static string? ValidacionReconocida(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("errors", out var errors) || errors.ValueKind != JsonValueKind.Object) return null;
        var messages = new List<string>();
        foreach (var field in errors.EnumerateObject())
        {
            if (field.Name is not ("Nombre" or "Correo" or "Contrasena" or "nombre" or "correo" or "contrasena") || field.Value.ValueKind != JsonValueKind.Array) return null;
            foreach (var item in field.Value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || !MensajesValidacion.Contains(item.GetString())) return null;
                messages.Add(item.GetString()!);
            }
        }
        return messages.Count == 0 ? null : string.Join(" ", messages.Distinct());
    }

    private static ResultadoAutenticacion Error(int? status, string codigo, string mensaje) => new(false, status, codigo, mensaje);
}
