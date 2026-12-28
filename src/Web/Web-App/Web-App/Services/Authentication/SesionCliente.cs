using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Web_App.Models.Authentication;
using Web_App.Models.Operational;

namespace Web_App.Services.Authentication;

public class SesionCliente(IHttpClientFactory factory, IConfiguration configuration, TimeProvider clock) : ISesionCliente
{
    private string? _token;
    private DateTimeOffset _vence;
    private RolIngreso? _rol;
    public string? IdentificadorUsuario { get; private set; }
    private int _ocupada;
    private long _version;
    private const long LimiteRespuestaListados = 16 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = CrearOpciones();
    private static readonly string[] MensajesValidacion =
    ["El correo es obligatorio.", "El correo no es válido.", "La contraseña es obligatoria."];

    public EstadoSesion Estado => new(_token != null && _vence > clock.GetUtcNow(), _ocupada != 0, _rol);
    public void Descartar()
    {
        Interlocked.Increment(ref _version);
        _token = null;
        _vence = default;
        _rol = null;
        IdentificadorUsuario = null;
    }

    public Task<ResultadoAutenticacion> IngresarAsync(SolicitudIngresoDto solicitud) =>
        EjecutarAsync("ingreso", solicitud);
    public Task<ResultadoAutenticacion> SalirAsync() => EjecutarAsync("salida");
    public Task<ResultadoAutenticacion> ConsultarIdentidadAsync() => EjecutarAsync("identidad");
    public Task<ResultadoAutenticacion> ProbarPasajeroAsync() => EjecutarAsync("prueba-pasajero");
    public Task<ResultadoAutenticacion> ProbarAdministradorAsync() => EjecutarAsync("prueba-administrador");

    public Task<RespuestaApiAdministracion> SolicitarAdministradorAsync(HttpMethod metodo, string ruta, string? json = null) =>
        SolicitarAsync(metodo, ruta, json, "La API denegó el acceso de administrador.");

    // Solicitud autenticada neutral al rol: el 403 no menciona al administrador.
    public Task<RespuestaApiAdministracion> SolicitarAutenticadaAsync(HttpMethod metodo, string ruta, string? json = null) =>
        SolicitarAsync(metodo, ruta, json, "La API denegó el acceso a esta operación.");

    public Task<RespuestaApiAdministracion> SolicitarAutenticadaAsync(HttpMethod metodo, string ruta, string? json, TimeSpan espera) =>
        SolicitarAsync(metodo, ruta, json, "La API denegó el acceso a esta operación.", espera);

    private async Task<RespuestaApiAdministracion> SolicitarAsync(HttpMethod metodo, string ruta, string? json, string textoDenegado, TimeSpan? espera = null)
    {
        if (!Estado.Autenticada || string.IsNullOrEmpty(_token)) return new(false, null, null, "Ingresá con una sesión activa.");
        if (!TryBaseUrl(configuration["Api:BaseUrl"], out var baseUrl)) return new(false, null, null, "La URL de la API no está configurada correctamente.");
        try
        {
            using var client = factory.CreateClient("Autenticacion");
            // El cliente nombrado limita las respuestas de autenticación a 64 KB; los listados administrativos
            // (p. ej. miles de servicios) necesitan más. El límite sigue acotado.
            client.MaxResponseContentBufferSize = LimiteRespuestaListados;
            if (espera is not null) client.Timeout = espera.Value;
            using var request = new HttpRequestMessage(metodo, new Uri(baseUrl!, ruta));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
            if (json != null) request.Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
            using var response = await client.SendAsync(request);
            string body = await response.Content.ReadAsStringAsync();
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) Descartar();
            var (codigo, importeActual) = CodigoDeApi(response, body);
            return response.IsSuccessStatusCode
                ? new(true, (int)response.StatusCode, body, "Operación completada.")
                : new(false, (int)response.StatusCode, null, response.StatusCode == System.Net.HttpStatusCode.Forbidden
                    ? textoDenegado : response.StatusCode == System.Net.HttpStatusCode.Unauthorized
                    ? "La sesión venció o no es válida. Ingresá nuevamente." : "La API no pudo completar la operación.",
                    MotivoDeApi(response, body), TramosParadosDeApi(response, body), codigo, importeActual);
        }
        catch (HttpRequestException) { return new(false, null, null, "No se pudo contactar con la API. Revisá la conexión y reintentá."); }
        catch (TaskCanceledException) { return new(false, null, null, "La solicitud agotó el tiempo de espera. Reintentá."); }
    }

    // Opt-in: solo 400 y 409 con cuerpo de texto plano (o una cadena JSON), 409 con un objeto JSON que trae «mensaje»
    // y los dos 403 del mostrador exponen el motivo de la API; el resto de las respuestas conserva su mensaje fijo.
    // El texto se recorta y se acota para no volcar cuerpos arbitrarios.
    private const int LimiteMotivoApi = 300;
    private static string? MotivoDeApi(HttpResponseMessage response, string body)
    {
        bool denegado = response.StatusCode == System.Net.HttpStatusCode.Forbidden;
        if (!denegado && response.StatusCode is not (System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.Conflict)) return null;
        string? media = response.Content.Headers.ContentType?.MediaType;
        string? texto = null;
        if (denegado || (response.StatusCode == System.Net.HttpStatusCode.Conflict && body.TrimStart().StartsWith('{')))
            texto = string.Equals(media, "application/json", StringComparison.OrdinalIgnoreCase) ? MensajeDeObjeto(body, denegado) : null;
        else if (string.Equals(media, "text/plain", StringComparison.OrdinalIgnoreCase)) texto = body;
        else if (body.TrimStart().StartsWith('"'))
        {
            try { texto = System.Text.Json.JsonSerializer.Deserialize<string>(body); }
            catch (System.Text.Json.JsonException) { texto = null; }
        }
        texto = texto?.Trim();
        if (string.IsNullOrEmpty(texto)) return null;
        return texto.Length > LimiteMotivoApi ? texto[..LimiteMotivoApi] : texto;
    }

    // FIN-045-03: el mostrador decide por el código, nunca por el texto.
    private static (string? Codigo, decimal? ImporteActual) CodigoDeApi(HttpResponseMessage response, string body)
    {
        if (response.StatusCode is not (System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Conflict)
            || body.Length > LimiteCuerpoParados || !body.TrimStart().StartsWith('{')) return (null, null);
        try
        {
            using var documento = JsonDocument.Parse(body);
            var raiz = documento.RootElement;
            var codigo = raiz.TryGetProperty("codigo", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
            var importe = raiz.TryGetProperty("importeActual", out var i) && i.ValueKind == JsonValueKind.Number
                && i.TryGetDecimal(out var valor) && valor > 0 ? valor : (decimal?)null;
            return (codigo, importe);
        }
        catch (JsonException) { return (null, null); }
    }

    // FIN-048: 409 {codigo: "requiereViajarParado", mensaje, tramos}. Un cuerpo incompleto o fuera de estos límites
    // (los mismos de Mobile) se trata como cualquier otro 409.
    private const int LimiteCuerpoParados = 8192, LimiteTramosParados = 10, LimiteNombreParada = 200;
    private static IReadOnlyList<Web_App.Models.Purchase.TramoParadoDto>? TramosParadosDeApi(HttpResponseMessage response, string body)
    {
        body = body.Trim();
        if (response.StatusCode != System.Net.HttpStatusCode.Conflict || body.Length > LimiteCuerpoParados || !body.StartsWith('{')) return null;
        try
        {
            using var documento = JsonDocument.Parse(body);
            if (!documento.RootElement.TryGetProperty("codigo", out var codigo) || codigo.ValueKind != JsonValueKind.String
                || codigo.GetString() != "requiereViajarParado"
                || !documento.RootElement.TryGetProperty("tramos", out var tramos)) return null;
            var lista = tramos.Deserialize<List<Web_App.Models.Purchase.TramoParadoDto>>(Json);
            return lista is { Count: > 0 and <= LimiteTramosParados }
                && lista.All(t => t is { Orden: > 0, OrigenNombre.Length: > 0 and <= LimiteNombreParada, DestinoNombre.Length: > 0 and <= LimiteNombreParada })
                && lista.Select(t => t.Orden).Distinct().Count() == lista.Count ? lista : null;
        }
        catch (JsonException) { return null; }
    }

    // Contrato {codigo, mensaje} de la API. En un 403 solo se aceptan los códigos del mostrador.
    private static string? MensajeDeObjeto(string body, bool soloMostrador)
    {
        try
        {
            using var documento = JsonDocument.Parse(body);
            var raiz = documento.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object || !raiz.TryGetProperty("mensaje", out var mensaje) || mensaje.ValueKind != JsonValueKind.String) return null;
            if (soloMostrador && !(raiz.TryGetProperty("codigo", out var codigo) && codigo.ValueKind == JsonValueKind.String
                && codigo.GetString() is "vendedorSinAgencia" or "vendedorNoAutorizado")) return null;
            return mensaje.GetString();
        }
        catch (JsonException) { return null; }
    }

    private async Task<ResultadoAutenticacion> EjecutarAsync(string operacion, SolicitudIngresoDto? solicitud = null)
    {
        if (Interlocked.CompareExchange(ref _ocupada, 1, 0) != 0)
            return Error(null, "ocupado", "Hay una solicitud en curso.");
        long version = Interlocked.Read(ref _version);
        bool ingreso = operacion == "ingreso", salida = operacion == "salida";
        ResultadoAutenticacion Fallo(int? status, string codigo, string mensaje) => Error(status, codigo,
            salida ? "Salida no confirmada. " + mensaje + " Puede reintentar el cierre." : mensaje);
        try
        {
            if (!TryBaseUrl(configuration["Api:BaseUrl"], out var baseUrl))
                return Fallo(null, "configuracion", "Configure Api:BaseUrl (Api__BaseUrl) con una URL HTTPS válida, sin credenciales, query ni fragmento.");
            if (ingreso)
            {
                if (Estado.Autenticada) return Error(null, "sesionExistente", "Cierre la sesión actual antes de ingresar.");
                var errores = new List<ValidationResult>();
                if (solicitud == null || !Validator.TryValidateObject(solicitud, new ValidationContext(solicitud), errores, true))
                    return Error(null, "validacion", string.Join(" ", errores.Select(e => e.ErrorMessage).DefaultIfEmpty("Complete el formulario.")));
            }
            else if (!Estado.Autenticada)
            {
                Descartar();
                return Fallo(null, "sesionInvalida", "La sesión local no es válida o venció. Ingrese nuevamente.");
            }

            using var client = factory.CreateClient("Autenticacion");
            using var request = new HttpRequestMessage(ingreso || salida ? HttpMethod.Post : HttpMethod.Get,
                new Uri(baseUrl!, "api/autenticacion/" + operacion));
            if (ingreso) request.Content = JsonContent.Create(solicitud, options: Json);
            else request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
            using var response = await client.SendAsync(request);
            int status = (int)response.StatusCode;
            if (version != Interlocked.Read(ref _version))
                return Fallo(status, "descartada", "La respuesta pertenece a una sesión descartada.");
            if (status == 401)
            {
                if (!ingreso) Descartar();
                return ingreso
                    ? Error(status, "ingresoRechazado", "No se pudo ingresar con las credenciales proporcionadas.")
                    : Fallo(status, "sesionInvalida", "La sesión no es válida o venció. Ingrese nuevamente.");
            }
            if (status == 403) return Fallo(status, "denegado", "La API denegó el acceso a esta operación.");
            if (status >= 500) return Fallo(status, "servidor", "El servicio no está disponible. Reintente más tarde.");
            if (salida && status == 204)
            {
                Descartar();
                return new(true, status, "salidaConfirmada", "Sesión cerrada.");
            }
            if (status != 200 && status != 400)
                return Fallo(status, "respuestaInvalida", "La respuesta del servicio no es válida.");
            string body = await response.Content.ReadAsStringAsync();
            if (version != Interlocked.Read(ref _version))
                return Fallo(status, "descartada", "La respuesta pertenece a una sesión descartada.");
            try
            {
                using var document = JsonDocument.Parse(body);
                if (status == 400)
                {
                    string? mensaje = ValidacionReconocida(document.RootElement);
                    return Fallo(status, mensaje == null ? "respuestaInvalida" : "validacion",
                        mensaje ?? "La respuesta de validación no es válida.");
                }
                if (salida || !FormaSesion(document.RootElement, ingreso))
                    return Fallo(status, "respuestaInvalida", "La respuesta del servicio no es válida.");
                if (ingreso)
                {
                    var dto = document.RootElement.Deserialize<RespuestaIngresoDto>(Json)!;
                    if (!FormaJwt(dto.Token) || !DateTimeOffset.TryParseExact(dto.VenceEnUtc, "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'",
                        CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var vence)
                        || vence <= clock.GetUtcNow() || vence > clock.GetUtcNow().AddDays(7) + DesfaseRelojTolerado)
                        return Error(status, "respuestaInvalida", "La respuesta de sesión no es válida.");
                    _token = dto.Token;
                    _vence = vence;
                    _rol = dto.Rol;
                    IdentificadorUsuario = dto.IdentificadorUsuario;
                }
                else
                {
                    // El DTO propio verifica el conversor real, no configuración MVC ajena.
                    _ = document.RootElement.Deserialize<RespuestaSesionDto>(Json);
                }
                return new(true, status, ingreso ? "ingresoConfirmado" : "autorizado",
                    ingreso ? "Sesión confirmada por la API." : "Operación autorizada por la API.");
            }
            catch (JsonException)
            {
                return Fallo(status, "respuestaInvalida", "La respuesta del servicio no es válida.");
            }
        }
        catch (HttpRequestException)
        {
            return Fallo(null, "red", "No se pudo contactar con la API. Revise la conexión y reintente.");
        }
        catch (OperationCanceledException)
        {
            return Fallo(null, "tiempoAgotado", "Se agotó el tiempo de espera. Reintente.");
        }
        finally { Interlocked.Exchange(ref _ocupada, 0); }
    }

    // FIN-024: la API desplegada calcula el vencimiento con su propio reloj; tolera un desfase chico entre servidores.
    private static readonly TimeSpan DesfaseRelojTolerado = TimeSpan.FromMinutes(5);

    // Compartida con los clientes públicos para aplicar la misma validación de Api:BaseUrl.
    internal static bool TryBaseUrl(string? value, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(value) || value.Contains('?') || value.Contains('#') || value.Contains('\\')
            || !Uri.TryCreate(value, UriKind.Absolute, out var parsed) || parsed.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrEmpty(parsed.Host) || parsed.UserInfo.Length != 0) return false;
        uri = new Uri(parsed.AbsoluteUri.TrimEnd('/') + "/");
        return true;
    }

    private static bool FormaSesion(JsonElement root, bool ingreso)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("identificadorUsuario", out var id) || id.ValueKind != JsonValueKind.String || !Opaco(id.GetString())
            || !root.TryGetProperty("rol", out var rol) || rol.ValueKind != JsonValueKind.String
            || !Enum.GetNames<RolIngreso>().Any(nombre => string.Equals(nombre, rol.GetString(), StringComparison.OrdinalIgnoreCase))) return false;
        return !ingreso || (root.TryGetProperty("token", out var token) && token.ValueKind == JsonValueKind.String
            && root.TryGetProperty("venceEnUtc", out var vence) && vence.ValueKind == JsonValueKind.String);
    }

    private static bool Opaco(string? value)
    {
        if (value == null || value.Length != 43 || value.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_')) return false;
        try
        {
            var bytes = Convert.FromBase64String(value.Replace('-', '+').Replace('_', '/') + "=");
            return bytes.Length == 32 && Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_') == value;
        }
        catch (FormatException) { return false; }
    }

    // Solo la forma compacta de un JWT: tres segmentos base64url no vacíos, sin relleno ni espacios. El cliente no
    // decodifica ni confía en el contenido; la API valida la firma y las claims.
    private const int LimiteLongitudJwt = 4096;
    private static bool FormaJwt(string? value)
    {
        if (value == null || value.Length > LimiteLongitudJwt) return false;
        var segmentos = value.Split('.');
        return segmentos.Length == 3 && segmentos.All(s => s.Length > 0 && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_'));
    }

    private static string? ValidacionReconocida(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("errors", out var errors) || errors.ValueKind != JsonValueKind.Object) return null;
        var messages = new List<string>();
        foreach (var field in errors.EnumerateObject())
        {
            if (field.Name is not ("Correo" or "Contrasena" or "correo" or "contrasena") || field.Value.ValueKind != JsonValueKind.Array) return null;
            foreach (var item in field.Value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || !MensajesValidacion.Contains(item.GetString())) return null;
                messages.Add(item.GetString()!);
            }
        }
        return messages.Count == 0 ? null : string.Join(" ", messages.Distinct());
    }

    private static ResultadoAutenticacion Error(int? status, string codigo, string mensaje) => new(false, status, codigo, mensaje);
    private static JsonSerializerOptions CrearOpciones()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }
}
