using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Web_App.Models.Purchase;
using Web_App.Models.Operational;
using Web_App.Services.Authentication;

namespace Web_App.Services.Purchase;

public sealed class CompraCliente
{
    private const string ErrorSeguro = "La API no pudo completar la compra. Revisá la conexión y verificá el estado del mismo intento.";
    // Contrato de la API (docs/reference/api.md, FIN-047): 400 al crear el intento; 409 al cotizar o iniciar el pago.
    private const string RechazoServicioSalido = "El servicio ya salió; no se puede comprar.";
    internal const string AvisoServicioSalido = "Este servicio ya salió y no se puede comprar. Buscá otro viaje.";
    internal static readonly TimeSpan EsperaCreacionPago = TimeSpan.FromSeconds(60);
    private static readonly JsonSerializerOptions Json = CrearJson();
    private readonly ISesionCliente sesion;

    public CompraCliente(ISesionCliente sesion)
    {
        this.sesion = sesion;
    }

    public async Task<ResultadoCompra<IniciarIntentoCompraResponseDto>> CrearIntentoAsync(
        IReadOnlyList<SeleccionTramoCompraDto> tramos, Guid? claveCreacion = null, bool aceptaParados = false)
    {
        var resultado = await EnviarAsync<IniciarIntentoCompraResponseDto>(HttpMethod.Post, "/api/intentos-compra",
            new IniciarIntentoCompraRequestDto { ClaveCreacion = claveCreacion, Tramos = tramos.ToList(), AceptaParados = aceptaParados }, ambigua: true,
            estadoServicioSalido: (int)HttpStatusCode.BadRequest);
        if (resultado.Tipo != TipoResultadoCompra.Exito || resultado.Datos is not { } intento) return resultado;

        return EsIntentoValido(intento)
            ? resultado
            : new(TipoResultadoCompra.Ambiguo, default, resultado.EstadoHttp,
                "No se pudo confirmar el resultado. Verificá el estado del mismo intento; no crees otro.");
    }

    public async Task<ResultadoCompra<IntentoPendienteResponseDto>> ObtenerIntentoPendienteAsync()
    {
        var respuesta = await sesion.SolicitarAutenticadaAsync(HttpMethod.Get, "/api/intentos-compra/pendiente", null);
        if (respuesta.Exito && respuesta.EstadoHttp == (int)HttpStatusCode.NoContent)
            return new(TipoResultadoCompra.SinPendiente, default, respuesta.EstadoHttp, "No hay una compra pendiente.");
        var resultado = Convertir<IntentoPendienteResponseDto>(respuesta, ambigua: false);
        if (resultado.Tipo != TipoResultadoCompra.Exito || resultado.Datos is not { } pendiente) return resultado;
        var valido = EsIntentoValido(pendiente.Intento)
            && (pendiente.Pago is null || EsPagoValido(pendiente.Pago, pendiente.Intento.IntentoId));
        return valido ? resultado : Error<IntentoPendienteResponseDto>(resultado.EstadoHttp, ErrorSeguro);
    }

    public async Task<ResultadoCompra<AsientosServicioDto>> ConsultarDisponibilidadAsientosAsync(string servicioId)
    {
        if (!EsIdentificadorValido(servicioId))
            return Error<AsientosServicioDto>(null, "El servicio no es válido.");

        var resultado = await EnviarAsync<AsientosServicioDto>(HttpMethod.Get,
            $"/api/servicios/{servicioId}/asientos", cuerpo: null, ambigua: false);
        if (resultado.Tipo != TipoResultadoCompra.Exito || resultado.Datos is not { } disponibilidad)
            return resultado;

        var valida = string.Equals(disponibilidad.ServicioId, servicioId, StringComparison.Ordinal)
            && !string.IsNullOrWhiteSpace(disponibilidad.SalidaId)
            && disponibilidad.Asientos is not null
            && disponibilidad.Asientos.All(asiento => asiento is not null && asiento.Numero > 0)
            && disponibilidad.Asientos.Select(asiento => asiento.Numero).Distinct().Count() == disponibilidad.Asientos.Count;
        return valida ? resultado : Error<AsientosServicioDto>(resultado.EstadoHttp, ErrorSeguro);
    }

    public Task<ResultadoCompra<CotizarCompraResponseDto>> ObtenerCotizacionAsync(string intentoId) =>
        EnviarAsync<CotizarCompraResponseDto>(HttpMethod.Get, Ruta(intentoId, "/cotizacion"), cuerpo: null, ambigua: false,
            estadoServicioSalido: (int)HttpStatusCode.Conflict);

    public async Task<ResultadoCompra<PagoResponseDto>> IniciarPagoAsync(string intentoId, string huella)
    {
        if (!EsIdentificadorValido(intentoId)) return Error<PagoResponseDto>(null, "El intento de compra no es válido.");
        if (!EsHuellaValida(huella)) return Error<PagoResponseDto>(null, "La cotización aceptada no es válida.");
        var ruta = Ruta(intentoId, "/pagos");
        // Solo la creación del pago espera más (la API fría puede tardar >15 s); el resto de las llamadas usa el tiempo habitual.
        var respuesta = await sesion.SolicitarAutenticadaAsync(HttpMethod.Post, ruta,
            JsonSerializer.Serialize(new IniciarPagoRequestDto { HuellaCotizacionAceptada = huella }, Json), EsperaCreacionPago);
        if (!respuesta.Exito && respuesta.EstadoHttp == (int)HttpStatusCode.Conflict)
        {
            if (respuesta.MotivoApi == RechazoServicioSalido) return Salido<PagoResponseDto>(respuesta.EstadoHttp);
            var actual = await ObtenerCotizacionAsync(intentoId);
            if (actual.Tipo == TipoResultadoCompra.ServicioSalido) return Salido<PagoResponseDto>(actual.EstadoHttp);
            return actual.Tipo == TipoResultadoCompra.Exito
                ? new(TipoResultadoCompra.CotizacionModificada, default, respuesta.EstadoHttp,
                    "El precio cambió. Revisá y aceptá nuevamente la cotización vigente.", actual.Datos)
                : Error<PagoResponseDto>(actual.EstadoHttp, "No se pudo cargar la cotización vigente. No se inició otro pago.");
        }
        var resultado = Convertir<PagoResponseDto>(respuesta, ambigua: true);
        if (resultado.Tipo != TipoResultadoCompra.Exito || resultado.Datos is not { } pago) return resultado;
        return EsPagoValido(pago, intentoId) ? resultado : Ambiguo<PagoResponseDto>(resultado.EstadoHttp);
    }

    public async Task<ResultadoCompra<SincronizarPagoResponseDto>> SincronizarPagoAsync(string intentoId)
    {
        var resultado = await EnviarAsync<SincronizarPagoResponseDto>(HttpMethod.Post, Ruta(intentoId, "/pagos/sincronizar"),
            cuerpo: null, ambigua: true);
        if (resultado.Tipo != TipoResultadoCompra.Exito || resultado.Datos is not { } sincronizacion) return resultado;
        var compraValida = sincronizacion.Compra is null
            || EsCompraValida(sincronizacion.Compra, intentoId, sincronizacion.Pago?.PagoId);
        return EsPagoValido(sincronizacion.Pago, intentoId) && compraValida
            ? resultado : Ambiguo<SincronizarPagoResponseDto>(resultado.EstadoHttp);
    }

    // FIN-041 S6: cancela el intento (y el pago sin completar). Idempotente: ante un resultado desconocido se puede reintentar.
    public async Task<ResultadoCompra<object>> CancelarIntentoAsync(string intentoId)
    {
        var ruta = Ruta(intentoId, "/cancelacion");
        if (string.IsNullOrEmpty(ruta)) return Error<object>(null, "El intento de compra no es válido.");
        var respuesta = await sesion.SolicitarAutenticadaAsync(HttpMethod.Post, ruta, null);
        // La API responde 204 sin cuerpo: Convertir<T> lo trataría como fallo.
        if (respuesta.Exito) return new(TipoResultadoCompra.Exito, null, respuesta.EstadoHttp, "La compra fue cancelada.");
        return respuesta.EstadoHttp switch
        {
            401 => Error<object>(401, "La sesión venció. Ingresá nuevamente."),
            404 => Error<object>(404, "No se encontró la compra. Volvé a los itinerarios."),
            409 => Error<object>(409, string.IsNullOrWhiteSpace(respuesta.MotivoApi)
                ? "No se puede cancelar la compra en su estado actual." : respuesta.MotivoApi),
            502 => Error<object>(502, "No se pudo confirmar la cancelación con Mercado Pago. Reintentá."),
            null or >= 500 => new(TipoResultadoCompra.Ambiguo, null, respuesta.EstadoHttp,
                "No se pudo confirmar la cancelación. Podés reintentarla: cancelar dos veces es seguro."),
            _ => Error<object>(respuesta.EstadoHttp, ErrorSeguro)
        };
    }

    private async Task<ResultadoCompra<T>> EnviarAsync<T>(HttpMethod metodo, string ruta, object? cuerpo, bool ambigua,
        int? estadoServicioSalido = null)
    {
        if (string.IsNullOrEmpty(ruta)) return Error<T>(null, "El intento de compra no es válido.");
        var json = cuerpo is null ? null : JsonSerializer.Serialize(cuerpo, Json);
        var respuesta = await sesion.SolicitarAutenticadaAsync(metodo, ruta, json);
        if (!respuesta.Exito && estadoServicioSalido is not null && respuesta.EstadoHttp == estadoServicioSalido
            && respuesta.MotivoApi == RechazoServicioSalido)
            return Salido<T>(respuesta.EstadoHttp);
        if (!respuesta.Exito && respuesta.TramosParados is { } parados)
            return new(TipoResultadoCompra.RequiereViajarParado, default, respuesta.EstadoHttp,
                "Todavía no reservamos ni cobramos nada. Para seguir tenés que aceptar viajar parado.", Parados: parados);
        return Convertir<T>(respuesta, ambigua);
    }

    private static ResultadoCompra<T> Salido<T>(int? status) =>
        new(TipoResultadoCompra.ServicioSalido, default, status, AvisoServicioSalido);

    private static ResultadoCompra<T> Convertir<T>(RespuestaApiAdministracion respuesta, bool ambigua)
    {
        if (!respuesta.Exito)
        {
            var estado = ambigua && (!respuesta.EstadoHttp.HasValue || respuesta.EstadoHttp >= 500)
                ? TipoResultadoCompra.Ambiguo : TipoResultadoCompra.Error;
            return new(estado, default, respuesta.EstadoHttp,
                estado == TipoResultadoCompra.Ambiguo ? "No se pudo confirmar el resultado. Verificá el estado del mismo intento; no crees otro." :
                respuesta.EstadoHttp == 401 ? "La sesión venció. Ingresá nuevamente." : ErrorSeguro);
        }
        try
        {
            var datos = string.IsNullOrWhiteSpace(respuesta.Contenido) ? default : JsonSerializer.Deserialize<T>(respuesta.Contenido, Json);
            return datos is null
                ? new(ambigua ? TipoResultadoCompra.Ambiguo : TipoResultadoCompra.Error, default, respuesta.EstadoHttp,
                    ambigua ? "No se pudo confirmar el resultado. Verificá el estado del mismo intento; no crees otro." : ErrorSeguro)
                : new(TipoResultadoCompra.Exito, datos, respuesta.EstadoHttp, "Operación completada.");
        }
        catch (JsonException)
        {
            return new(ambigua ? TipoResultadoCompra.Ambiguo : TipoResultadoCompra.Error, default, respuesta.EstadoHttp,
                ambigua ? "No se pudo confirmar el resultado. Verificá el estado del mismo intento; no crees otro." : ErrorSeguro);
        }
    }

    private static ResultadoCompra<T> Error<T>(int? status, string message) =>
        new(TipoResultadoCompra.Error, default, status, message);

    private static bool EsIdentificadorValido(string? identificador) =>
        !string.IsNullOrWhiteSpace(identificador)
        && System.Text.RegularExpressions.Regex.IsMatch(identificador, "^[A-Za-z0-9-]+$");

    private static string Ruta(string intentoId, string sufijo) =>
        EsIdentificadorValido(intentoId)
            ? $"/api/intentos-compra/{intentoId}{sufijo}" : string.Empty;

    private static bool EsIntentoValido(IniciarIntentoCompraResponseDto? intento) =>
        intento is not null
        && EsIdentificadorValido(intento.IntentoId)
        && intento.Itinerario?.Tramos is { Count: > 0 } legs
        && legs.All(leg => leg is not null && leg.Orden > 0 && !string.IsNullOrWhiteSpace(leg.ServicioId))
        && EsUtcNoPredeterminado(intento.HoldVenceEn);

    private static bool EsPagoValido(PagoResponseDto? pago, string intentoId) =>
        pago is not null
        && EsIdentificadorValido(pago.PagoId)
        && EsIdentificadorValido(pago.IntentoId)
        && string.Equals(pago.IntentoId, intentoId, StringComparison.Ordinal)
        && Enum.IsDefined(typeof(EstadoPago), pago.Estado)
        && EsUtcNoPredeterminado(pago.HoldVenceEn);

    private static bool EsCompraValida(CompraConfirmadaResponseDto? compra, string intentoId, string? pagoId) =>
        compra is not null
        && EsIdentificadorValido(compra.CompraId)
        && string.Equals(compra.IntentoId, intentoId, StringComparison.Ordinal)
        && EsIdentificadorValido(compra.PagoId)
        && string.Equals(compra.PagoId, pagoId, StringComparison.Ordinal)
        && EsUtcNoPredeterminado(compra.ConfirmadoUtc)
        && compra.Tickets is { Count: > 0 } tickets
        && tickets.All(ticket => ticket is not null
            && EsIdentificadorValido(ticket.TicketId)
            && ticket.Orden > 0
            && !string.IsNullOrWhiteSpace(ticket.ServicioId)
            && !string.IsNullOrWhiteSpace(ticket.TramoId)
            && !string.IsNullOrWhiteSpace(ticket.QrOpaco));

    private static bool EsUtcNoPredeterminado(DateTime fecha) =>
        fecha != default && fecha.Kind == DateTimeKind.Utc;

    private static ResultadoCompra<T> Ambiguo<T>(int? status) =>
        new(TipoResultadoCompra.Ambiguo, default, status,
            "No se pudo confirmar el resultado. Verificá el estado del mismo intento; no crees otro.");

    private static bool EsHuellaValida(string huella) =>
        huella.Length == 64 && huella.All(Uri.IsHexDigit);

    private static JsonSerializerOptions CrearJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }
}
