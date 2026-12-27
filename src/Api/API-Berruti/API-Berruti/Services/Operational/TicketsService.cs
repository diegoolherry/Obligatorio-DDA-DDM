using System.Text.Json;
using System.Text.Json.Serialization;
using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Operational;
using API_Berruti.Services.Location;

namespace API_Berruti.Services.Operational;

// El cobrador autenticado no está asignado al servicio indicado (L9). El controller lo responde como 403.
public sealed class CobradorNoAsignadoException : Exception
{
    public CobradorNoAsignadoException() : base("El cobrador no está asignado a este servicio.") { }
}

// MVP-006 L18: idValidacion no es un UUID. El controller lo responde como 400.
public sealed class IdValidacionInvalidaException : ArgumentException
{
    public IdValidacionInvalidaException() : base("El identificador de validación no es un UUID válido.") { }
}

// MVP-006 L18: la clave ya fue procesada por otro cobrador. El controller lo responde como 409.
public sealed class ValidacionDeOtroCobradorException : Exception
{
    public ValidacionDeOtroCobradorException() : base("El identificador de validación pertenece a otro cobrador.") { }
}

// MVP-005. Estado de un ticket: anulado (FIN-013: el pago de su compra fue devuelto) > utilizado (tiene marca de uso) >
// vencido (su día de servicio, en hora de Uruguay, es anterior al día actual de Uruguay) > sinUsar. La zona horaria es la académica de la sección "Ubicacion".
public sealed class TicketsService : ITicketsService
{
    // qr_opaco mide hasta 128 caracteres ASCII; el emitido son 64 hexadecimales. Cualquier otra cosa no puede existir.
    private const int LongitudMaximaQr = 128;

    // La respuesta guardada para un idValidacion usa el mismo JSON que el contrato HTTP (camelCase, enums como texto),
    // así un reintento deserializa exactamente lo que el primer escaneo devolvió.
    private static readonly JsonSerializerOptions OpcionesJson = CrearOpcionesJson();

    private readonly ITicketsRepository _repositorio;
    // MVP-006: opcional para no cambiar a quien solo valida tickets; con él, un código que no es de ticket se busca entre los abonos.
    private readonly IAbonosValidacionRepository? _abonos;
    // MVP-006 L18: opcional; sin él (o sin idValidacion en la solicitud) no hay idempotencia.
    private readonly IValidacionesProcesadasRepository? _procesadas;
    private readonly TimeProvider _reloj;
    private readonly TimeZoneInfo _zona;

    public TicketsService(ITicketsRepository repositorio, TimeProvider reloj, ParametrosUbicacion parametros, IAbonosValidacionRepository? abonos = null,
        IValidacionesProcesadasRepository? procesadas = null)
    {
        _repositorio = repositorio;
        _procesadas = procesadas;
        _abonos = abonos;
        _reloj = reloj;
        _zona = parametros.ZonaHoraria;
    }

    public async Task<ListaTicketsPasajeroDto> ListarDelPasajeroAsync(string identificadorPublico, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(identificadorPublico))
            throw new UnauthorizedAccessException("La identidad del pasajero es obligatoria.");
        var hoy = HoyLocal();
        var registros = await _repositorio.ListarDePasajeroAsync(identificadorPublico, cancellationToken);
        var dtos = registros.Select(r => (Registro: r, Dto: Mapear(r, hoy))).ToList();
        return new ListaTicketsPasajeroDto
        {
            Vigentes = dtos.Where(x => x.Dto.Estado == EstadoTicket.SinUsar)
                .OrderBy(x => x.Registro.Salida).ThenBy(x => x.Registro.Orden).Select(x => x.Dto).ToList(),
            Anteriores = dtos.Where(x => x.Dto.Estado != EstadoTicket.SinUsar)
                .OrderByDescending(x => x.Registro.Salida).ThenByDescending(x => x.Registro.Orden).Select(x => x.Dto).ToList()
        };
    }

    public async Task<ResultadoValidacionTicketDto> ValidarAsync(
        string identificadorPublicoCobrador,
        ValidarTicketRequestDto solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        if (string.IsNullOrWhiteSpace(identificadorPublicoCobrador))
            throw new UnauthorizedAccessException("La identidad del cobrador es obligatoria.");
        if (string.IsNullOrWhiteSpace(solicitud.ServicioId) || string.IsNullOrWhiteSpace(solicitud.QrOpaco))
            throw new ArgumentException("El código y el tramo son obligatorios.");
        var idValidacion = NormalizarIdValidacion(solicitud.IdValidacion);

        var cobradorId = await _repositorio.BuscarCobradorIdAsync(identificadorPublicoCobrador, cancellationToken);
        var qr = solicitud.QrOpaco.Trim();
        var servicioId = solicitud.ServicioId.Trim();
        // L9: solo en los servicios asignados. Se decide antes de leer o consumir cualquier ticket: el UPDATE no cambia
        // y un cobrador no asignado nunca llega a él. Las asignaciones son sembradas (no hay endpoint que las quite).
        if (!await _repositorio.EstaAsignadoAsync(cobradorId, servicioId, cancellationToken))
            throw new CobradorNoAsignadoException();

        // MVP-006 L18: sin clave (o sin repositorio de claves) el comportamiento es el de siempre.
        if (idValidacion is null || _procesadas is null) return await ProcesarAsync(qr, servicioId, cobradorId, cancellationToken);

        // Con clave, el efecto y el registro de la clave son una sola transacción (ver IValidacionesProcesadasRepository).
        ResultadoValidacionTicketDto? propio = null;
        var guardada = await _procesadas.EjecutarAsync(idValidacion, cobradorId, AhoraUtc(), async token =>
        {
            propio = await ProcesarAsync(qr, servicioId, cobradorId, token);
            return JsonSerializer.Serialize(propio, OpcionesJson);
        }, cancellationToken);
        if (!guardada.Repetida) return propio ?? throw new InvalidOperationException("La validación no produjo respuesta.");
        if (!string.Equals(guardada.CobradorId, cobradorId, StringComparison.Ordinal)) throw new ValidacionDeOtroCobradorException();
        return JsonSerializer.Deserialize<ResultadoValidacionTicketDto>(guardada.RespuestaJson, OpcionesJson)
            ?? throw new InvalidOperationException("La respuesta guardada de la validación no se pudo leer.");
    }

    // La decisión y su efecto: ticket (UPDATE condicional) o, si el código no es de ticket, abono (descuento condicional).
    private async Task<ResultadoValidacionTicketDto> ProcesarAsync(string qr, string servicioId, string cobradorId, CancellationToken cancellationToken)
    {
        if (!TieneFormatoDeQr(qr)) return new ResultadoValidacionTicketDto { Resultado = ResultadoValidacion.CodigoInexistente };

        // Microsegundos, la precisión de datetime(6): lo devuelto coincide exactamente con lo guardado.
        var ahoraUtc = AhoraUtc();
        var hoy = HoyLocal();

        // La decisión es esta única sentencia condicional; ninguna lectura previa decide si se consume.
        var consumido = await _repositorio.ConsumirAsync(qr, servicioId, cobradorId, ahoraUtc, hoy, cancellationToken);
        var registro = await _repositorio.BuscarPorQrAsync(qr, cancellationToken);

        if (consumido)
        {
            if (registro is null) throw new InvalidOperationException("El ticket consumido no se pudo leer.");
            return new ResultadoValidacionTicketDto { Resultado = ResultadoValidacion.Valido, Ticket = Describir(registro), UsadoUtc = ahoraUtc };
        }

        // Prioridad de los rechazos: anulado por devolución, otro tramo, ya utilizado, vencido (un pago devuelto invalida el
        // ticket en cualquier tramo; el tramo ajeno manda aunque el ticket esté usado).
        if (registro is null)
        {
            // MVP-006: no es un ticket; el mismo escáner puede traer un abono. Sin repositorio de abonos o sin abono: inexistente.
            var abono = _abonos is null ? null : await ValidarAbonoAsync(qr, servicioId, hoy, cancellationToken);
            return abono ?? new ResultadoValidacionTicketDto { Resultado = ResultadoValidacion.CodigoInexistente };
        }
        if (registro.PagoDevuelto)
            return new ResultadoValidacionTicketDto { Resultado = ResultadoValidacion.AnuladoPorDevolucion, Ticket = Describir(registro) };
        if (!string.Equals(registro.ServicioId, servicioId, StringComparison.OrdinalIgnoreCase))
            return new ResultadoValidacionTicketDto { Resultado = ResultadoValidacion.TramoIncorrecto, Ticket = Describir(registro) };
        if (registro.UsadoUtc is not null)
            return new ResultadoValidacionTicketDto { Resultado = ResultadoValidacion.YaUtilizado, Ticket = Describir(registro), UsadoUtc = registro.UsadoUtc };
        if (registro.Salida.Date < hoy)
            return new ResultadoValidacionTicketDto { Resultado = ResultadoValidacion.Vencido, Ticket = Describir(registro) };
        // Sin uso, del tramo y vigente, pero el UPDATE no lo consumió: estado imposible; nunca se informa éxito.
        throw new InvalidOperationException("El ticket cumple las condiciones pero no se consumió.");
    }

    // MVP-006 T2b. Nulo si el código no es de un abono. El descuento es la única decisión: una sentencia condicional que
    // exige saldo > 0, conjunto vigente y sin suspender, día dentro del mes y el par de paradas del tramo elegido (en
    // cualquier sentido, RN-13). Solo si no afecta ninguna fila se lee el abono para informar el motivo.
    private async Task<ResultadoValidacionTicketDto?> ValidarAbonoAsync(string qr, string servicioId, DateTime hoy, CancellationToken cancellationToken)
    {
        var tramo = await _abonos!.BuscarParDelServicioAsync(servicioId, cancellationToken);
        // Dos vueltas como máximo: si el descuento falla pero la lectura ya no encuentra motivo, el estado cambió entre las
        // dos sentencias (por ejemplo, se reactivó el conjunto) y se vuelve a intentar una vez.
        for (var intento = 0; intento < 2; intento++)
        {
            if (tramo is not null)
            {
                var descontado = await _abonos.DescontarAsync(qr, tramo, hoy, cancellationToken);
                if (descontado is not null) return RespuestaAbono(ResultadoValidacionAbono.Valido, descontado);
            }
            var registro = await _abonos.BuscarPorQrAsync(qr, cancellationToken);
            if (registro is null) return null;
            var rechazo = MotivoDeRechazo(registro, tramo, hoy);
            if (rechazo is not null) return RespuestaAbono(rechazo.Value, registro);
        }
        // Cumple todo y aun así no se descontó dos veces: estado imposible; nunca se informa éxito.
        throw new InvalidOperationException("El abono cumple las condiciones pero no se descontó.");
    }

    // Prioridad: otro tramo > vencido (mes terminado o conjunto reemplazado) > noVigente (mes aún sin comenzar) > suspendido
    // > sin saldo (el tramo ajeno manda primero, como en los tickets; un conjunto reemplazado nunca será vigente: vencido).
    private static ResultadoValidacionAbono? MotivoDeRechazo(AbonoRegistroValidacion abono, ParDeTramo? tramo, DateTime hoy)
    {
        var mismoPar = tramo is not null
            && ((abono.ExtremoAId == tramo.OrigenId && abono.ExtremoBId == tramo.DestinoId)
                || (abono.ExtremoAId == tramo.DestinoId && abono.ExtremoBId == tramo.OrigenId));
        if (!mismoPar) return ResultadoValidacionAbono.TramoIncorrecto;
        if (!abono.Vigente || hoy.Date > abono.VigenteHasta.Date) return ResultadoValidacionAbono.Vencido;
        if (hoy.Date < abono.VigenteDesde.Date) return ResultadoValidacionAbono.NoVigente;
        if (abono.Suspendida) return ResultadoValidacionAbono.Suspendido;
        if (abono.Saldo <= 0) return ResultadoValidacionAbono.SinSaldo;
        return null;
    }

    private static ResultadoValidacionTicketDto RespuestaAbono(ResultadoValidacionAbono resultado, AbonoRegistroValidacion abono) => new()
    {
        Tipo = TipoCodigoValidado.Abono,
        Abono = new AbonoValidadoDto
        {
            Resultado = resultado,
            AbonoId = abono.AbonoId,
            Orden = abono.Orden,
            OrigenNombre = abono.ExtremoANombre,
            DestinoNombre = abono.ExtremoBNombre,
            Iniciales = abono.Iniciales,
            Saldo = abono.Saldo,
            VigenteDesde = DateOnly.FromDateTime(abono.VigenteDesde),
            VigenteHasta = DateOnly.FromDateTime(abono.VigenteHasta)
        }
    };

    private DateTime AhoraUtc()
    {
        var ticks = _reloj.GetUtcNow().UtcDateTime.Ticks;
        return new DateTime(ticks - ticks % 10, DateTimeKind.Utc);
    }

    // MVP-006 L18: nulo = sin clave. Con valor debe ser un UUID en formato 8-4-4-4-12 (mayúsculas o minúsculas); la clave
    // se normaliza a minúsculas para que el mismo UUID escrito distinto sea la misma clave. Vacío o con espacios no es válido.
    private static string? NormalizarIdValidacion(string? valor)
    {
        if (valor is null) return null;
        if (!Guid.TryParseExact(valor, "D", out var guid)) throw new IdValidacionInvalidaException();
        return guid.ToString("D");
    }

    private static JsonSerializerOptions CrearOpcionesJson()
    {
        var opciones = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opciones.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return opciones;
    }

    // Día actual en Uruguay a las 00:00 (kind sin especificar: igual que Servicio.Salida).
    private DateTime HoyLocal() =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(_reloj.GetUtcNow().UtcDateTime, _zona).Date, DateTimeKind.Unspecified);

    private static bool TieneFormatoDeQr(string qr) =>
        qr.Length is > 0 and <= LongitudMaximaQr && qr.All(char.IsAsciiLetterOrDigit);

    // También la usa ComprasService (FIN-019) para que ambos listados informen el mismo estado.
    internal static TicketPasajeroDto Mapear(TicketRegistro registro, DateTime hoy) => new()
    {
        TicketId = registro.TicketId,
        Estado = registro.PagoDevuelto ? EstadoTicket.Anulado
            : registro.UsadoUtc is not null ? EstadoTicket.Utilizado
            : registro.Salida.Date < hoy ? EstadoTicket.Vencido
            : EstadoTicket.SinUsar,
        ServicioId = registro.ServicioId,
        TramoId = registro.TramoId,
        OrigenNombre = registro.OrigenNombre,
        DestinoNombre = registro.DestinoNombre,
        Salida = registro.Salida,
        Llegada = registro.Llegada,
        PoliticaAsiento = registro.PoliticaAsiento,
        NumeroAsiento = registro.NumeroAsiento,
        QrOpaco = registro.QrOpaco,
        UsadoUtc = registro.UsadoUtc,
        Parado = registro.Parado
    };

    private static TicketValidadoDto Describir(TicketRegistro registro) => new()
    {
        TicketId = registro.TicketId,
        ServicioId = registro.ServicioId,
        TramoId = registro.TramoId,
        OrigenNombre = registro.OrigenNombre,
        DestinoNombre = registro.DestinoNombre,
        Salida = registro.Salida,
        Llegada = registro.Llegada,
        Parado = registro.Parado
    };
}
