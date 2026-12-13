using System.Security.Claims;
using API_Berruti.Controllers.Operational;
using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Operational;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

// FIN-040: cancelar un intento de compra en curso. Cubre el invariante de pagos (nunca liberar el hold con un pago
// vivo o aprobado) y el orden de las operaciones: la orden del proveedor se cancela y concilia antes de vencer el hold.
static class CancelacionIntentoChecks
{
    private const string Pasajero = "PAX-cancel";
    private const string Intento = "IC-cancel";
    private const string Referencia = "11111111-1111-1111-1111-111111111111";
    private static readonly Guid ClaveCreacion = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTime Ahora = new(2026, 12, 13, 19, 0, 0, DateTimeKind.Utc);

    public static async Task RunAsync(Action<bool, string> check)
    {
        await ServicioAsync(check);
        await ControladorAsync(check);
    }

    private static async Task ServicioAsync(Action<bool, string> check)
    {
        // Sin pago: solo se vence el hold, sin llamar al proveedor.
        var (servicio, confirmaciones, repo, checkout) = Crear(snapshot: null);
        await servicio.CancelarAsync(Pasajero, Intento);
        check(repo.Calls == 1 && repo.LastOwner == Pasajero && repo.LastIntento == Intento,
            "cancel without payment expires the hold of the owner's attempt");
        check(checkout.Events.Count == 0 && confirmaciones.ConciliateCalls == 0,
            "cancel without payment does not call the provider nor reconcile");

        // Pago pendiente con orden sin pagar: se cancela la orden, se concilia como Rechazado y recién después vence el hold.
        (servicio, confirmaciones, repo, checkout) = Crear(Resultado(EstadoPago.Pendiente, "order-1"));
        checkout.QueryResponses = [Orden(EstadoPago.Pendiente, 0m)];
        checkout.CancelResponse = Orden(EstadoPago.Rechazado, 0m);
        confirmaciones.OnConciliate = (orden, _) => Resultado(orden.Estado, "order-1");
        repo.Antes = () => check(confirmaciones.ConciliateCalls == 1, "hold expires only after the cancelled order was reconciled");
        await servicio.CancelarAsync(Pasajero, Intento);
        check(string.Join(",", checkout.Events) == "get,cancel", "pending order is read and then cancelled at the provider");
        check(checkout.LastCancelKey == ConciliacionesPagoService.ClaveCancelacion(ClaveCreacion),
            "provider cancellation reuses the stable cancellation idempotency key");
        check(confirmaciones.LastPaymentId == "PG-cancel" && confirmaciones.Snapshot!.Registro.Pago.Estado == EstadoPago.Rechazado,
            "cancelled order is reconciled so the payment becomes Rechazado");
        check(repo.Calls == 1, "hold is expired after cancelling a pending unpaid order");

        // Pago sin orden registrada: se busca por referencia antes de cancelar.
        (servicio, confirmaciones, repo, checkout) = Crear(Resultado(EstadoPago.Desconocido, null));
        checkout.SearchResponse = Orden(EstadoPago.Pendiente, 0m);
        checkout.CancelResponse = Orden(EstadoPago.Rechazado, 0m);
        confirmaciones.OnConciliate = (orden, _) => Resultado(orden.Estado, "order-1");
        await servicio.CancelarAsync(Pasajero, Intento);
        check(string.Join(",", checkout.Events) == "search,cancel" && checkout.LastSearchReference == Referencia && repo.Calls == 1,
            "unknown payment without stored order is located by reference, cancelled and released");

        (servicio, confirmaciones, repo, checkout) = Crear(Resultado(EstadoPago.Pendiente, null));
        checkout.SearchResponse = null;
        await Throws<CancelacionIntentoNoVerificadaException>(() => servicio.CancelarAsync(Pasajero, Intento), check,
            "payment whose provider order cannot be located is not cancelled");
        check(repo.Calls == 0 && checkout.CancelCalls == 0, "unlocated order keeps the hold and sends no cancellation");

        // Orden ya cancelada en el proveedor: se concilia sin volver a cancelar.
        (servicio, confirmaciones, repo, checkout) = Crear(Resultado(EstadoPago.Pendiente, "order-1"));
        checkout.QueryResponses = [Orden(EstadoPago.Rechazado, 0m)];
        confirmaciones.OnConciliate = (orden, _) => Resultado(orden.Estado, "order-1");
        await servicio.CancelarAsync(Pasajero, Intento);
        check(checkout.CancelCalls == 0 && confirmaciones.ConciliateCalls == 1 && repo.Calls == 1,
            "order already rejected at the provider is reconciled and released without another cancel");

        // Rechazos: con monto pagado, orden aprobada o en proceso no se cancela nada.
        foreach (var (estado, pagado, nombre) in new[]
                 {
                     (EstadoPago.Aprobado, 350m, "approved provider order"),
                     (EstadoPago.Pendiente, 100m, "pending provider order with a paid amount"),
                     (EstadoPago.Desconocido, 0m, "provider order still in process")
                 })
        {
            (servicio, confirmaciones, repo, checkout) = Crear(Resultado(EstadoPago.Pendiente, "order-1"));
            checkout.QueryResponses = [Orden(estado, pagado)];
            await Throws<CancelacionIntentoNoPermitidaException>(() => servicio.CancelarAsync(Pasajero, Intento), check,
                $"{nombre} rejects the cancellation");
            check(checkout.CancelCalls == 0 && confirmaciones.ConciliateCalls == 0 && repo.Calls == 0,
                $"{nombre} leaves the order, the payment and the hold unchanged");
        }

        foreach (var estado in new[] { EstadoPago.Aprobado, EstadoPago.DevolucionPendiente })
        {
            (servicio, confirmaciones, repo, checkout) = Crear(Resultado(estado, "order-1"));
            await Throws<CancelacionIntentoNoPermitidaException>(() => servicio.CancelarAsync(Pasajero, Intento), check,
                $"{estado} payment rejects the cancellation");
            check(checkout.Events.Count == 0 && confirmaciones.ConciliateCalls == 0 && repo.Calls == 0,
                $"{estado} payment leaves the provider, the payment and the hold unchanged");
        }

        (servicio, confirmaciones, repo, checkout) = Crear(Resultado(EstadoPago.Aprobado, "order-1", conCompra: true));
        await Throws<CancelacionIntentoNoPermitidaException>(() => servicio.CancelarAsync(Pasajero, Intento), check,
            "confirmed purchase rejects the cancellation");
        check(checkout.Events.Count == 0 && repo.Calls == 0, "confirmed purchase keeps its hold and provider untouched");

        // Pago rechazado o devuelto: no queda nada que cancelar en el proveedor.
        foreach (var estado in new[] { EstadoPago.Rechazado, EstadoPago.Devuelto })
        {
            (servicio, confirmaciones, repo, checkout) = Crear(Resultado(estado, "order-1"));
            await servicio.CancelarAsync(Pasajero, Intento);
            check(checkout.Events.Count == 0 && confirmaciones.ConciliateCalls == 0 && repo.Calls == 1,
                $"{estado} payment only expires the hold");
        }

        // Fallos del proveedor: el hold sigue vigente.
        (servicio, confirmaciones, repo, checkout) = Crear(Resultado(EstadoPago.Pendiente, "order-1"));
        checkout.QueryException = new HttpRequestException("network");
        await Throws<CancelacionIntentoNoVerificadaException>(() => servicio.CancelarAsync(Pasajero, Intento), check,
            "provider read failure reports an unverified cancellation");
        check(repo.Calls == 0 && checkout.CancelCalls == 0, "provider read failure keeps the hold");

        (servicio, confirmaciones, repo, checkout) = Crear(Resultado(EstadoPago.Pendiente, "order-1"));
        checkout.QueryResponses = [Orden(EstadoPago.Pendiente, 0m)];
        checkout.CancelException = new InvalidOperationException("provider refused");
        await Throws<CancelacionIntentoNoVerificadaException>(() => servicio.CancelarAsync(Pasajero, Intento), check,
            "provider cancel failure reports an unverified cancellation");
        check(repo.Calls == 0 && confirmaciones.ConciliateCalls == 0, "provider cancel failure keeps payment and hold");

        (servicio, confirmaciones, repo, checkout) = Crear(Resultado(EstadoPago.Pendiente, "order-1"));
        checkout.QueryResponses = [Orden(EstadoPago.Pendiente, 0m)];
        checkout.CancelResponse = Orden(EstadoPago.Pendiente, 0m);
        await Throws<CancelacionIntentoNoVerificadaException>(() => servicio.CancelarAsync(Pasajero, Intento), check,
            "cancel response that is not a verified cancellation is rejected");
        check(repo.Calls == 0 && confirmaciones.ConciliateCalls == 0, "unverified cancel response keeps payment and hold");

        // Si la conciliación termina con otra cosa (p. ej. una aprobación ganó la carrera), no se libera el hold.
        (servicio, confirmaciones, repo, checkout) = Crear(Resultado(EstadoPago.Pendiente, "order-1"));
        checkout.QueryResponses = [Orden(EstadoPago.Pendiente, 0m)];
        checkout.CancelResponse = Orden(EstadoPago.Rechazado, 0m);
        confirmaciones.OnConciliate = (_, _) => Resultado(EstadoPago.Aprobado, "order-1", conCompra: true);
        await Throws<CancelacionIntentoNoPermitidaException>(() => servicio.CancelarAsync(Pasajero, Intento), check,
            "reconciliation that does not end rejected refuses the cancellation");
        check(repo.Calls == 0, "reconciliation that does not end rejected keeps the hold");

        // Una orden que no coincide con el pago al conciliar no se convierte en 500: es una cancelación sin verificar.
        (servicio, confirmaciones, repo, checkout) = Crear(Resultado(EstadoPago.Pendiente, "order-1"));
        checkout.QueryResponses = [Orden(EstadoPago.Pendiente, 0m)];
        checkout.CancelResponse = Orden(EstadoPago.Rechazado, 0m);
        confirmaciones.OnConciliate = (_, _) => throw new InvalidOperationException("La respuesta de checkout no coincide con el pago reservado.");
        await Throws<CancelacionIntentoNoVerificadaException>(() => servicio.CancelarAsync(Pasajero, Intento), check,
            "reconciliation mismatch after cancelling reports an unverified cancellation");
        check(repo.Calls == 0, "reconciliation mismatch keeps the hold");

        // El repositorio revalida bajo el lock: su rechazo llega intacto al llamador.
        (servicio, confirmaciones, repo, checkout) = Crear(snapshot: null);
        repo.Exception = new CancelacionIntentoNoPermitidaException("pago en curso");
        await Throws<CancelacionIntentoNoPermitidaException>(() => servicio.CancelarAsync(Pasajero, Intento), check,
            "locked revalidation rejection propagates to the caller");

        (servicio, _, repo, _) = Crear(snapshot: null);
        await Throws<ArgumentException>(() => servicio.CancelarAsync(Pasajero, " "), check, "blank attempt id is rejected");
        await Throws<ArgumentException>(() => servicio.CancelarAsync("", Intento), check, "blank passenger id is rejected");
        check(repo.Calls == 0, "invalid arguments do not touch the hold");
    }

    private static async Task ControladorAsync(Action<bool, string> check)
    {
        var tipo = typeof(CancelacionesIntentoController);
        var ruta = tipo.GetCustomAttributes(typeof(RouteAttribute), false).Cast<RouteAttribute>().SingleOrDefault();
        var autorizacion = tipo.GetCustomAttributes(typeof(AuthorizeAttribute), false).Cast<AuthorizeAttribute>().SingleOrDefault();
        var accion = tipo.GetMethod(nameof(CancelacionesIntentoController.Cancelar));
        check(ruta?.Template == "api/intentos-compra/{intentoId}/cancelacion", "cancel endpoint route");
        check(autorizacion?.Roles == "Pasajero", "cancel endpoint requires the Pasajero role");
        check(accion?.GetCustomAttributes(typeof(HttpPostAttribute), false).Length == 1, "cancel endpoint is a POST");

        var servicio = new FakeCancelacionesService();
        var respuesta = await Controlador(servicio, Pasajero).Cancelar(Intento);
        check(respuesta is NoContentResult && servicio.LastOwner == Pasajero && servicio.LastIntento == Intento,
            "successful cancel returns 204 for the authenticated passenger");

        check(await Controlador(servicio, null).Cancelar(Intento) is UnauthorizedResult, "missing identity returns 401");

        servicio.Exception = new CancelacionIntentoNoPermitidaException("El pago ya fue aprobado.");
        check(await Controlador(servicio, Pasajero).Cancelar(Intento) is ConflictObjectResult { Value: "El pago ya fue aprobado." },
            "not allowed cancellation returns 409 with the reason");
        servicio.Exception = new CancelacionIntentoNoVerificadaException("No se pudo confirmar.");
        check(await Controlador(servicio, Pasajero).Cancelar(Intento) is ObjectResult { StatusCode: 502, Value: "No se pudo confirmar." },
            "unverified provider cancellation returns 502");
        servicio.Exception = new KeyNotFoundException("otro dueño");
        check(await Controlador(servicio, Pasajero).Cancelar(Intento) is NotFoundResult, "unknown or foreign attempt returns 404");
        servicio.Exception = new ArgumentException("inválido");
        check(await Controlador(servicio, Pasajero).Cancelar(Intento) is BadRequestObjectResult, "invalid input returns 400");
        servicio.Exception = new UnauthorizedAccessException();
        check(await Controlador(servicio, Pasajero).Cancelar(Intento) is UnauthorizedResult, "inactive passenger returns 401");
        servicio.Exception = new Exception("secreto interno");
        check(await Controlador(servicio, Pasajero).Cancelar(Intento) is ObjectResult { StatusCode: 500, Value: "Error interno del servidor" },
            "unexpected failure is sanitized as 500");
    }

    private static CancelacionesIntentoController Controlador(ICancelacionesIntentoService servicio, string? pasajero)
    {
        var identidad = pasajero is null ? new ClaimsIdentity() : new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, pasajero)], "test");
        return new CancelacionesIntentoController(servicio)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identidad) } }
        };
    }

    private static (CancelacionesIntentoService, FakeConfirmationRepository, FakeCancelacionesRepository, FakeMercadoPagoCheckoutClient)
        Crear(ResultadoConciliacionPago? snapshot)
    {
        var confirmaciones = new FakeConfirmationRepository(snapshot);
        var repo = new FakeCancelacionesRepository();
        var checkout = new FakeMercadoPagoCheckoutClient();
        var servicio = new CancelacionesIntentoService(confirmaciones, repo, checkout, new FakeTimeProvider(Ahora));
        return (servicio, confirmaciones, repo, checkout);
    }

    private static ResultadoConciliacionPago Resultado(EstadoPago estado, string? ordenId, bool conCompra = false) =>
        new(new RegistroPago(new Pago
        {
            Id = "PG-cancel",
            IntentoId = Intento,
            ImporteEsperado = 350m,
            ImportePagado = estado == EstadoPago.Aprobado ? 350m : 0m,
            Moneda = "UYU",
            Estado = estado,
            ClaveCreacion = ClaveCreacion,
            OrdenProveedorId = ordenId,
            CreadoUtc = Ahora.AddMinutes(-3),
            ActualizadoUtc = Ahora.AddMinutes(-3)
        }, Ahora.AddMinutes(12), false),
            conCompra ? new CompraConfirmadaResponseDto { CompraId = "CO-cancel", IntentoId = Intento, PagoId = "PG-cancel" } : null,
            false);

    private static OrdenCheckoutMercadoPago Orden(EstadoPago estado, decimal pagado) => new()
    {
        Id = "order-1",
        ReferenciaExterna = Referencia,
        Importe = 350m,
        ImportePagado = pagado,
        Moneda = "UYU",
        Estado = estado,
        CheckoutUrl = "https://www.mercadopago.com.uy/checkout/cancel"
    };

    private static async Task Throws<T>(Func<Task> accion, Action<bool, string> check, string nombre) where T : Exception
    {
        try
        {
            await accion();
            check(false, nombre);
        }
        catch (T)
        {
            check(true, nombre);
        }
    }
}

sealed class FakeCancelacionesRepository : ICancelacionesIntentoRepository
{
    public int Calls { get; private set; }
    public string? LastOwner { get; private set; }
    public string? LastIntento { get; private set; }
    public Exception? Exception { get; set; }
    public Action? Antes { get; set; }

    public Task ExpirarHoldAsync(string identificadorPublico, string intentoId, CancellationToken cancellationToken = default)
    {
        Antes?.Invoke();
        if (Exception is not null) return Task.FromException(Exception);
        Calls++;
        LastOwner = identificadorPublico;
        LastIntento = intentoId;
        return Task.CompletedTask;
    }
}

sealed class FakeCancelacionesService : ICancelacionesIntentoService
{
    public string? LastOwner { get; private set; }
    public string? LastIntento { get; private set; }
    public Exception? Exception { get; set; }

    public Task CancelarAsync(string identificadorPublico, string intentoId, CancellationToken cancellationToken = default)
    {
        LastOwner = identificadorPublico;
        LastIntento = intentoId;
        return Exception is null ? Task.CompletedTask : Task.FromException(Exception);
    }
}
