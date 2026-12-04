using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Operational;
using API_Berruti.Services.Operational;

// FIN-017 T7 (S3): confirmation side of the transaction-contract FAKE. It does NOT run ConfirmacionesCompraRepository
// (that needs MySQL row locks). It orchestrates the same steps under one semaphore, but the decision, the issuance
// plan and the seat-occupancy predicate are the REAL production code: PoliticaConfirmacionCompra.Decidir,
// EmisionCompra.Preparar and OcupacionAsientosCompra. The unique keys are mirrored by hand (uq_compra_intento,
// uq_compra_pago, uq_ticket_compra_servicio, uq_ticket_qr_opaco); the real model's indexes are asserted separately.
internal sealed record ConfirmationResult(
    Compra? Purchase, IReadOnlyList<Ticket> Tickets, bool RefundPending, DecisionConfirmacion? Decision, bool Replayed);

internal sealed partial class TransactionContractRepository
{
    private readonly List<TramoIntentoCompra> _selections = [];
    private readonly Dictionary<string, Pago> _payments = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<TramoPago>> _paymentPrices = new(StringComparer.Ordinal);
    private readonly List<Compra> _purchases = [];
    private readonly List<CompraServicio> _purchaseServices = [];
    private readonly List<Ticket> _tickets = [];
    private int _purchaseCounter;
    private int _purchaseServiceCounter;
    private int _ticketCounter;
    private int _injected;

    public IReadOnlyList<Compra> Purchases => _purchases;
    public IReadOnlyList<Ticket> Tickets => _tickets;
    public int IssuanceCounters => _purchaseCounter + _purchaseServiceCounter + _ticketCounter;

    private void RecordSelection(
        string attemptId,
        IReadOnlyList<(TramoItinerarioDto Leg, Servicio Service)> legs,
        IReadOnlyList<(string DepartureId, int Seat, int Boarding, int Alighting)> allocated)
    {
        var next = 0;
        foreach (var (leg, service) in legs)
        {
            var assigned = service.PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica ? allocated[next++] : default;
            var seats = service.PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica;
            _selections.Add(new TramoIntentoCompra
            {
                IntentoId = attemptId, Orden = leg.Orden, ServicioId = leg.ServicioId, TramoId = leg.TramoId,
                OrigenId = leg.Origen.Id!, OrigenNombre = leg.Origen.Nombre ?? string.Empty,
                DestinoId = leg.Destino.Id!, DestinoNombre = leg.Destino.Nombre ?? string.Empty,
                Salida = leg.Salida, Llegada = leg.Llegada, Importe = leg.Importe, PoliticaAsiento = service.PoliticaAsiento,
                NumeroAsiento = seats ? assigned.Seat : null,
                SalidaId = seats ? service.SalidaId : null,
                OrdenEmbarque = seats ? service.OrdenEmbarque : null,
                OrdenDesembarque = seats ? service.OrdenDesembarque : null
            });
        }
    }

    // Confirmed occupancy through the REAL ticket -> purchase leg -> attempt selection query and overlap predicate.
    private bool ConfirmedConflict(string departureId, int seat, int boarding, int alighting)
    {
        var candidate = new TramoIntentoCompra
        {
            IntentoId = "IC-candidate", SalidaId = departureId, NumeroAsiento = seat, PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica,
            OrdenEmbarque = boarding, OrdenDesembarque = alighting
        };
        return OcupacionAsientosCompra.TicketsConfirmados(_tickets.AsQueryable(), _purchaseServices.AsQueryable(), _selections.AsQueryable())
            .Any(OcupacionAsientosCompra.Superpuestos(candidate));
    }

    public string ReservePayment(string attemptId, string paymentId, decimal? expectedAmount = null)
    {
        if (!_attempts.ContainsKey(attemptId)) throw new KeyNotFoundException("The attempt does not exist.");
        var legs = _selections.Where(selection => selection.IntentoId == attemptId).OrderBy(selection => selection.Orden).ToList();
        var total = legs.Sum(leg => leg.Importe);
        _payments[paymentId] = new Pago
        {
            Id = paymentId, IntentoId = attemptId, ImporteEsperado = expectedAmount ?? total, Moneda = "UYU",
            Estado = EstadoPago.Pendiente, ClaveCreacion = Guid.NewGuid()
        };
        _paymentPrices[paymentId] = legs.Select(leg => new TramoPago { PagoId = paymentId, IntentoId = attemptId, Orden = leg.Orden, Importe = leg.Importe }).ToList();
        return paymentId;
    }

    // Simulates drift the live holds should make impossible (a bypassed write, a manual fix): a confirmed ticket from
    // another attempt appears on a seat/interval before the held attempt is confirmed.
    public void InjectConfirmedTicket(string departureId, int seat, int boarding, int alighting)
    {
        var id = $"IC-inj-{++_injected}";
        _selections.Add(new TramoIntentoCompra
        {
            IntentoId = id, Orden = 1, ServicioId = $"svc-{id}", TramoId = $"tramo-{id}", OrigenId = "o", OrigenNombre = "o", DestinoId = "d", DestinoNombre = "d",
            PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica, NumeroAsiento = seat, SalidaId = departureId,
            OrdenEmbarque = boarding, OrdenDesembarque = alighting
        });
        _purchaseServices.Add(new CompraServicio { Id = $"CS-{id}", CompraId = $"CO-{id}", IntentoId = id, PagoId = $"PG-{id}", Orden = 1, Importe = 1m });
        _tickets.Add(new Ticket { Id = $"TI-{id}", CompraServicioId = $"CS-{id}", QrOpaco = $"inj-{id}" });
    }

    // Same drift for a live hold owned by another attempt.
    public void InjectLiveHold(string departureId, int seat, int boarding, int alighting) =>
        _holds.Add(($"IC-inj-{++_injected}", departureId, seat, boarding, alighting, clock.GetUtcNow().UtcDateTime.AddMinutes(15)));

    private bool StillAvailable(string attemptId, DateTime nowUtc)
    {
        foreach (var leg in _selections.Where(selection => selection.IntentoId == attemptId && selection.NumeroAsiento.HasValue))
        {
            var ownHold = _holds.Any(hold => hold.AttemptId == attemptId && hold.DepartureId == leg.SalidaId && hold.Seat == leg.NumeroAsiento &&
                hold.Boarding == leg.OrdenEmbarque && hold.Alighting == leg.OrdenDesembarque);
            var otherLiveHold = _holds.Any(hold => hold.AttemptId != attemptId && hold.DepartureId == leg.SalidaId && hold.Seat == leg.NumeroAsiento &&
                hold.Expiry > nowUtc && Overlap(leg.OrdenEmbarque!.Value, leg.OrdenDesembarque!.Value, hold.Boarding, hold.Alighting));
            var confirmed = OcupacionAsientosCompra.TicketsConfirmados(_tickets.AsQueryable(), _purchaseServices.AsQueryable(), _selections.AsQueryable())
                .Any(OcupacionAsientosCompra.Superpuestos(leg));
            if (!ownHold || otherLiveHold || confirmed) return false;
        }
        return true;
    }

    public async Task<ConfirmationResult> ConfirmAsync(string attemptId, string paymentId, EstadoPago providerState, CancellationToken cancellationToken = default)
    {
        await _transaction.WaitAsync(cancellationToken);
        try
        {
            var attempt = _attempts[attemptId];
            var payment = _payments[paymentId];
            var existing = _purchases.SingleOrDefault(purchase => purchase.IntentoId == attemptId);
            if (existing is not null)
            {
                if (existing.PagoId == paymentId)
                    return new ConfirmationResult(existing, TicketsOf(existing), false, null, true);
                // A second approved payment for an already purchased attempt never issues again: refund follow-up.
                if (providerState == EstadoPago.Aprobado) payment.Estado = EstadoPago.DevolucionPendiente;
                return new ConfirmationResult(null, [], payment.Estado == EstadoPago.DevolucionPendiente, null, false);
            }

            payment.Estado = providerState;
            payment.OrdenProveedorId = $"TEST-{paymentId}";
            if (providerState == EstadoPago.Aprobado) payment.ImportePagado = payment.ImporteEsperado;
            var now = clock.GetUtcNow().UtcDateTime;
            var available = payment.ImportePagado == payment.ImporteEsperado && StillAvailable(attemptId, now);
            var decision = PoliticaConfirmacionCompra.Decidir(
                payment.Estado, new DateTimeOffset(attempt.HoldVenceEn, TimeSpan.Zero), new DateTimeOffset(now, TimeSpan.Zero), available);
            if (decision == DecisionConfirmacion.SeguimientoDevolucion)
            {
                payment.Estado = EstadoPago.DevolucionPendiente;
                return new ConfirmationResult(null, [], true, decision, false);
            }
            if (decision != DecisionConfirmacion.Confirmar) return new ConfirmationResult(null, [], false, decision, false);

            var legs = _selections.Where(selection => selection.IntentoId == attemptId).OrderBy(selection => selection.Orden).ToList();
            var serviceIds = legs.Select(_ => $"CS-{++_purchaseServiceCounter}").ToList();
            var ticketIds = legs.Select(_ => $"TI-{++_ticketCounter}").ToList();
            var plan = EmisionCompra.Preparar(new RegistroPago(payment, attempt.HoldVenceEn, false), _paymentPrices[paymentId], legs,
                $"CO-{++_purchaseCounter}", serviceIds, ticketIds, DateTime.SpecifyKind(now, DateTimeKind.Utc));
            // Mirrors uq_compra_intento, uq_compra_pago, uq_ticket_compra_servicio and uq_ticket_qr_opaco.
            if (_purchases.Any(purchase => purchase.IntentoId == plan.Compra.IntentoId || purchase.PagoId == plan.Compra.PagoId) ||
                plan.Tickets.Any(ticket => _tickets.Any(existingTicket => existingTicket.CompraServicioId == ticket.CompraServicioId || existingTicket.QrOpaco == ticket.QrOpaco)))
                throw new InvalidOperationException("Duplicate purchase or ticket would violate a unique index.");
            _purchases.Add(plan.Compra);
            _purchaseServices.AddRange(plan.Servicios);
            _tickets.AddRange(plan.Tickets);
            return new ConfirmationResult(plan.Compra, plan.Tickets, false, decision, false);
        }
        finally { _transaction.Release(); }
    }

    private List<Ticket> TicketsOf(Compra purchase)
    {
        var serviceIds = _purchaseServices.Where(service => service.CompraId == purchase.Id).Select(service => service.Id).ToHashSet(StringComparer.Ordinal);
        return _tickets.Where(ticket => serviceIds.Contains(ticket.CompraServicioId)).ToList();
    }
}
