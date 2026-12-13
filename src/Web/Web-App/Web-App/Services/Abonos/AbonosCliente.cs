using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Web_App.Models.Abonos;
using Web_App.Models.Operational;
using Web_App.Services.Authentication;

namespace Web_App.Services.Abonos;

// Resultado de una operación de abonos. Datos solo existe si la API confirmó con una respuesta válida.
// Incierto: no hubo respuesta utilizable (sin conexión, tiempo agotado, 5xx o cuerpo ilegible); no se sabe si la API aplicó el cambio.
public sealed record ResultadoAbonos<T>(T? Datos, int? EstadoHttp, string? Error, bool Incierto = false) where T : class
{
    public bool Exito => Datos is not null && Error is null;
}

// MVP-006-T3: cliente de los endpoints de abonos del administrador y del pasajero. Nunca inventa un resultado:
// un cuerpo que no se puede leer se informa como incierto (escritura) o como error de lectura, no como éxito.
public class AbonosCliente(ISesionCliente sesion)
{
    public const string ErrorIncierto = "No se recibió una respuesta confirmada del sistema. No sabemos si el cambio se aplicó.";
    private const string Base = "api/administracion/abonos";
    private static readonly JsonSerializerOptions Json = CrearOpciones();

    public Task<ResultadoAbonos<List<OpcionItinerarioAbonoDto>>> ListarOpcionesAsync(string origenId, string destinoId, string mes) =>
        EnviarAsync<List<OpcionItinerarioAbonoDto>>(HttpMethod.Get,
            $"{Base}/opciones-itinerario?origenId={Uri.EscapeDataString(origenId)}&destinoId={Uri.EscapeDataString(destinoId)}&mes={Uri.EscapeDataString(mes)}",
            null, admin: true, mutacion: false, mensaje404: "No hay itinerarios entre esas paradas en ese mes (o una de las paradas ya no existe).");

    public Task<ResultadoAbonos<AsignacionAbonosDto>> AsignarAsync(AsignarAbonosRequestDto solicitud) =>
        EnviarAsync<AsignacionAbonosDto>(HttpMethod.Post, $"{Base}/asignaciones", solicitud, admin: true, mutacion: true,
            mensaje404: "No se encontró un pasajero activo con ese correo, o no hay itinerario entre las paradas en ese mes.");

    public Task<ResultadoAbonos<AsignacionAbonosDto>> RenovarAsync(string asignacionId, RenovarAbonosRequestDto solicitud) =>
        EnviarAsync<AsignacionAbonosDto>(HttpMethod.Post, $"{Base}/asignaciones/{Uri.EscapeDataString(asignacionId)}/renovar", solicitud,
            admin: true, mutacion: true, mensaje404: "El conjunto ya no existe o no hay servicios entre sus paradas en ese mes.");

    public Task<ResultadoAbonos<AsignacionAbonosDto>> SuspenderAsync(string asignacionId) => CambiarSuspensionAsync(asignacionId, "suspender");
    public Task<ResultadoAbonos<AsignacionAbonosDto>> ReactivarAsync(string asignacionId) => CambiarSuspensionAsync(asignacionId, "reactivar");

    public Task<ResultadoAbonos<List<AsignacionAbonosDto>>> ListarAsignacionesAsync(string correoPasajero) =>
        EnviarAsync<List<AsignacionAbonosDto>>(HttpMethod.Get, $"{Base}/asignaciones?correoPasajero={Uri.EscapeDataString(correoPasajero)}",
            null, admin: true, mutacion: false, mensaje404: "No existe un pasajero con ese correo.");

    public Task<ResultadoAbonos<ListaAbonosPasajeroDto>> ListarMisAbonosAsync() =>
        EnviarAsync<ListaAbonosPasajeroDto>(HttpMethod.Get, "api/abonos", null, admin: false, mutacion: false, mensaje404: null);

    private Task<ResultadoAbonos<AsignacionAbonosDto>> CambiarSuspensionAsync(string asignacionId, string accion) =>
        EnviarAsync<AsignacionAbonosDto>(HttpMethod.Post, $"{Base}/asignaciones/{Uri.EscapeDataString(asignacionId)}/{accion}", null,
            admin: true, mutacion: true, mensaje404: "El conjunto ya no existe. Consultá la lista.");

    private async Task<ResultadoAbonos<T>> EnviarAsync<T>(HttpMethod metodo, string ruta, object? cuerpo, bool admin, bool mutacion, string? mensaje404)
        where T : class
    {
        var json = cuerpo is null ? null : JsonSerializer.Serialize(cuerpo, Json);
        var respuesta = admin
            ? await sesion.SolicitarAdministradorAsync(metodo, ruta, json)
            : await sesion.SolicitarAutenticadaAsync(metodo, ruta, json);
        if (!respuesta.Exito) return Fallo<T>(respuesta, mutacion, mensaje404);
        try
        {
            var datos = string.IsNullOrWhiteSpace(respuesta.Contenido) ? null : JsonSerializer.Deserialize<T>(respuesta.Contenido, Json);
            return datos is null ? Ilegible<T>(respuesta.EstadoHttp, mutacion) : new(datos, respuesta.EstadoHttp, null);
        }
        catch (JsonException) { return Ilegible<T>(respuesta.EstadoHttp, mutacion); }
    }

    // Un 2xx sin cuerpo válido no confirma nada: en una escritura es incierto; en una consulta, un error de lectura.
    private static ResultadoAbonos<T> Ilegible<T>(int? estado, bool mutacion) where T : class =>
        mutacion
            ? new(null, estado, ErrorIncierto, Incierto: true)
            : new(null, estado, "La respuesta de la API no tiene el formato esperado. Reintentá.");

    private static ResultadoAbonos<T> Fallo<T>(RespuestaApiAdministracion respuesta, bool mutacion, string? mensaje404) where T : class
    {
        var estado = respuesta.EstadoHttp;
        // Sin respuesta HTTP o con 5xx, una escritura puede haberse aplicado igual.
        if (mutacion && (estado is null || estado >= 500)) return new(null, estado, ErrorIncierto, Incierto: true);
        var texto = estado switch
        {
            400 => respuesta.MotivoApi ?? "Los datos enviados no son válidos. Revisalos y reintentá.",
            409 => respuesta.MotivoApi ?? "La operación entra en conflicto con el estado actual de los abonos.",
            404 when mensaje404 is not null => mensaje404,
            _ => respuesta.Mensaje
        };
        return new(null, estado, texto);
    }

    private static JsonSerializerOptions CrearOpciones()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }
}

// Mes calendario «yyyy-MM» y hora de Uruguay (UTC-3, sin horario de verano), igual que la API (Ubicacion:ZonaHoraria).
public static class MesesAbono
{
    private static readonly string[] Nombres =
        ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"];
    public static readonly TimeSpan DesfaseUruguay = TimeSpan.FromHours(-3);

    public static DateTime AhoraUruguay(TimeProvider reloj) => reloj.GetUtcNow().UtcDateTime + DesfaseUruguay;

    // FIN-036: fecha por defecto de la búsqueda; la zona del servidor (p. ej. UTC) no debe adelantar el día.
    public static DateOnly HoyUruguay(TimeProvider reloj) => DateOnly.FromDateTime(AhoraUruguay(reloj));

    public static string Clave(DateOnly fecha) => fecha.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public static bool TryLeer(string? mes, out DateOnly primerDia)
    {
        primerDia = default;
        return mes is not null && DateOnly.TryParseExact(mes + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out primerDia);
    }

    // El mes en curso y los doce siguientes para cubrir diciembre del año próximo.
    public static IReadOnlyList<string> Disponibles(TimeProvider reloj, int cantidad = 13)
    {
        var hoy = DateOnly.FromDateTime(AhoraUruguay(reloj));
        var primero = new DateOnly(hoy.Year, hoy.Month, 1);
        return [.. Enumerable.Range(0, cantidad).Select(i => Clave(primero.AddMonths(i)))];
    }

    public static bool EsActualOFuturo(string? mes, TimeProvider reloj) =>
        TryLeer(mes, out var primerDia) && string.CompareOrdinal(Clave(primerDia), Disponibles(reloj, 1)[0]) >= 0;

    // «Diciembre 2026».
    public static string Etiqueta(string mes) =>
        TryLeer(mes, out var d) ? char.ToUpperInvariant(Nombres[d.Month - 1][0]) + Nombres[d.Month - 1][1..] + " " + d.Year : mes;

    public static (DateOnly Desde, DateOnly Hasta) Vigencia(string mes)
    {
        TryLeer(mes, out var desde);
        return (desde, desde.AddMonths(1).AddDays(-1));
    }

    public static string Fecha(DateOnly fecha) => fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
