using System.Reflection;
using API_Berruti.Data;
using API_Berruti.DTOs.Catalogo;
using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Catalogo;
using API_Berruti.Repositories.Operational;
using API_Berruti.Services.Catalogo;
using API_Berruti.Services.Operational;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using MySql.EntityFrameworkCore.Extensions;

// FIN-017 T7 / FIN-003 (S3): interval seat sale over departures made by the REAL catalog generator.
//
// What is REAL production code here: OcupacionAsientosCompra, IntentosCompraRepository.IntervalsOverlap, the EF model
// (indexes), GeneracionServiciosService, ItinerariosService, IntentosCompraService, PoliticaConfirmacionCompra and
// EmisionCompra. What is a FAKE: the persistence/locking of purchase creation and confirmation
// (TransactionContractRepository, which reimplements IntentosCompraRepository/ConfirmacionesCompraRepository logic under one
// semaphore), and the in-memory generation/search repositories. The real repositories need MySQL FOR UPDATE and are only
// exercised by tests/MySqlPurchase (see docs/how-to/purchase-test-checks.md).
internal static class IntervalSalesChecks
{
    private static Action<string, bool> _check = (_, _) => { };

    public static async Task RunAsync(string json, Action<string, bool> check)
    {
        _check = check;
        RealPredicateChecks(check);
        RealModelChecks(check);

        var world = await GeneratedWorld.BuildAsync(json);
        check("generated world: a catalog departure has four stops and six pair-services sharing one Salida",
            world.Departure1.Id != world.Departure2.Id && world.StopCount == 4
            && world.Services.Count(s => s.SalidaId == world.Departure1.Id) == 6);

        await Section(nameof(AdjacencyAndSeparationAsync), () => AdjacencyAndSeparationAsync(world, check));
        await Section(nameof(OverlapAsync), () => OverlapAsync(world, check));
        await Section(nameof(InvalidIntervalsAsync), () => InvalidIntervalsAsync(world, check));
        await Section(nameof(DeparturesAsync), () => DeparturesAsync(world, check));
        await Section(nameof(DepartedServiceAsync), () => DepartedServiceAsync(world, check));
        await Section(nameof(ConcurrencyAsync), () => ConcurrencyAsync(world, check));
        await Section(nameof(ConfirmationAsync), () => ConfirmationAsync(world, check));
    }

    // An unexpected exception in a scenario (for example a purchase that should have succeeded) is a failed check, not a crash.
    private static async Task Section(string name, Func<Task> scenario)
    {
        try { await scenario(); }
        catch (Exception exception) { _check($"{name} completed without an unexpected {exception.GetType().Name}: {exception.Message}", false); }
    }

    // FIN-036: REAL search with the controlled clock. A service whose departure (Uruguay time, UTC-3) already passed cannot be bought.
    private static async Task DepartedServiceAsync(GeneratedWorld world, Action<string, bool> check)
    {
        var before = world.Create();
        var service = world.Svc(world.Departure1, 1, 2);
        var departureUtc = DateTime.SpecifyKind(service.Salida.AddHours(3), DateTimeKind.Utc);
        before.Clock.Advance(departureUtc.AddMinutes(-1) - before.Clock.Now.UtcDateTime);
        var attempt = await before.Buy(service);
        check("FIN-036: one minute before the departure the service can still be bought", attempt.IntentoId.Length > 0 && before.Repo.Holds.Count == 1);

        var exact = world.Create();
        exact.Clock.Advance(departureUtc - exact.Clock.Now.UtcDateTime);
        await Expect<ServicioYaSalioException>(() => exact.Buy(service), "FIN-047: at the departure instant the service already departed");

        var after = world.Create();
        after.Clock.Advance(departureUtc.AddMinutes(1) - after.Clock.Now.UtcDateTime);
        await Expect<ServicioYaSalioException>(() => after.Buy(service), "FIN-036: a service that already departed is rejected as departed");
        check("FIN-036: the rejected departed purchase reserves nothing", after.Repo.Holds.Count == 0);

        var otherDay = world.Create();
        otherDay.Clock.Advance(departureUtc.AddDays(-1).AddHours(5) - otherDay.Clock.Now.UtcDateTime);
        check("FIN-036: another date is not filtered by hour", (await otherDay.Buy(service)).IntentoId.Length > 0);
    }

    // REAL: pure predicates, exhaustively compared to the "share a stop-to-stop segment" definition.
    private static void RealPredicateChecks(Action<string, bool> check)
    {
        var overlap = typeof(IntentosCompraRepository).GetMethod("IntervalsOverlap", BindingFlags.Static | BindingFlags.NonPublic)!;
        bool Overlap(int a, int b, int c, int d) => (bool)overlap.Invoke(null, [a, b, c, d])!;
        bool SharesSegment(int a, int b, int c, int d) => Enumerable.Range(a, b - a).Intersect(Enumerable.Range(c, d - c)).Any();
        bool Candidate(TramoIntentoCompra existing, int c, int d) =>
            new[] { existing }.AsQueryable().Any(OcupacionAsientosCompra.Superpuestos(Selection("IC-new", "SA-1", 1, c, d)));
        bool CandidateInterval(TramoIntentoCompra existing, int c, int d) =>
            new[] { existing }.AsQueryable().Any(OcupacionAsientosCompra.IntervalosSuperpuestos(Selection("IC-new", "SA-1", 99, c, d)));

        var mismatches = 0;
        var pairs = 0;
        for (var a = 1; a <= 6; a++)
        for (var b = a + 1; b <= 6; b++)
        for (var c = 1; c <= 6; c++)
        for (var d = c + 1; d <= 6; d++)
        {
            pairs++;
            var expected = SharesSegment(a, b, c, d);
            var existing = Selection("IC-old", "SA-1", 1, a, b);
            if (Overlap(a, b, c, d) != expected || Overlap(c, d, a, b) != expected ||
                Candidate(existing, c, d) != expected || CandidateInterval(existing, c, d) != expected)
                mismatches++;
        }
        check($"REAL: IntervalsOverlap and both OcupacionAsientosCompra predicates equal the shared-segment rule for all {pairs} interval pairs in 1..6, in both argument orders", mismatches == 0);
        check("REAL: adjacency [1,3)+[3,5) does not conflict, inclusion [1,5)/[2,3) conflicts, partial overlap [1,3)/[2,4) conflicts, separation [1,2)/[3,4) does not, identical [2,4) conflicts",
            !Overlap(1, 3, 3, 5) && Overlap(1, 5, 2, 3) && Overlap(1, 3, 2, 4) && !Overlap(1, 2, 3, 4) && Overlap(2, 4, 2, 4));

        // Invalid candidate intervals never match anything: the repository must (and does) reject them first.
        var existingWide = Selection("IC-old", "SA-1", 1, 1, 5);
        check("REAL: a candidate with boarding >= alighting matches no occupancy, so ValidarParadasServicioAsync must reject it before seat selection",
            !Candidate(existingWide, 3, 3) && !Candidate(existingWide, 4, 2) && !CandidateInterval(existingWide, 4, 2));
        var source = File.ReadAllText("src/Api/API-Berruti/API-Berruti/Repositories/Operational/IntentosCompraRepository.cs");
        var validate = source.IndexOf("await ValidarParadasServicioAsync(servicio, actual.OrigenId", StringComparison.Ordinal);
        var select = source.IndexOf("numeroAsiento = await SeleccionarAsientoAsync(", StringComparison.Ordinal); // main passes the arguments on the next lines
        var early = source.IndexOf("await ValidarParadasServicioAsync(actual.Servicio", StringComparison.Ordinal);
        check("STATIC SOURCE: stop/interval validation (boarding < alighting, stops equal the Salida's ordered stops) runs before the counter and before seat selection",
            early > 0 && validate > early && select > validate && source.IndexOf("contadores.IncrementarAsync(PrefijoIntento)", StringComparison.Ordinal) > early
            && source.Contains("servicio.OrdenEmbarque >= servicio.OrdenDesembarque"));

        // Same departure/seat/interval but a different attempt only: an attempt never conflicts with its own selection.
        check("REAL: a confirmed selection of the same attempt is not a conflict for itself",
            !new[] { Selection("IC-same", "SA-1", 1, 1, 3) }.AsQueryable().Any(OcupacionAsientosCompra.Superpuestos(Selection("IC-same", "SA-1", 1, 1, 3))));
    }

    // REAL: the unique indexes that make purchase/ticket creation idempotent live in the EF model.
    private static void RealModelChecks(Action<string, bool> check)
    {
        using var context = new BerrutiDbContext(new DbContextOptionsBuilder<BerrutiDbContext>()
            .UseMySQL("server=127.0.0.1;database=berrutilocal;user=offline_metadata;password=placeholder").Options);
        bool Unique(Type type, string name, params string[] properties)
        {
            var index = context.Model.FindEntityType(type)?.GetIndexes().SingleOrDefault(i => i.GetDatabaseName() == name);
            return index is { IsUnique: true } && index.Properties.Select(p => p.Name).SequenceEqual(properties);
        }
        check("REAL model: one purchase per attempt and per payment (uq_compra_intento, uq_compra_pago)",
            Unique(typeof(Compra), "uq_compra_intento", nameof(Compra.IntentoId)) && Unique(typeof(Compra), "uq_compra_pago", nameof(Compra.PagoId)));
        check("REAL model: one ticket per purchase leg and unique opaque QR (uq_ticket_compra_servicio, uq_ticket_qr_opaco)",
            Unique(typeof(Ticket), "uq_ticket_compra_servicio", nameof(Ticket.CompraServicioId)) && Unique(typeof(Ticket), "uq_ticket_qr_opaco", nameof(Ticket.QrOpaco)));
        check("REAL model: purchase legs are unique per purchase and order (uq_compra_servicio_orden)",
            Unique(typeof(CompraServicio), "uq_compra_servicio_orden", nameof(CompraServicio.CompraId), nameof(CompraServicio.Orden)));
        var service = context.GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model.FindEntityType(typeof(Servicio))!;
        check("REAL model: a service interval needs boarding < alighting (ck_servicio_rango_paradas) and its two ordered stops of the Salida",
            service.GetCheckConstraints().Any(c => c.Name == "ck_servicio_rango_paradas" && c.Sql.Contains("orden_embarque < orden_desembarque"))
            && service.GetForeignKeys().Count(fk => fk.PrincipalEntityType.ClrType == typeof(ParadaSalida)) == 2);
    }

    // FAKE repository + REAL generator/search/service: adjacency reuses the seat; separation reuses it.
    private static async Task AdjacencyAndSeparationAsync(GeneratedWorld world, Action<string, bool> check)
    {
        var adjacent = world.Create();
        var first = await adjacent.Buy(world.Svc(world.Departure1, 1, 2));
        var second = await adjacent.Buy(world.Svc(world.Departure1, 2, 3));
        var third = await adjacent.Buy(world.Svc(world.Departure1, 3, 4));
        check("FAKE repo/REAL service: adjacent generated pair-services [1,2),[2,3),[3,4) of one Salida reuse the only seat",
            adjacent.Repo.Holds.Count == 3 && adjacent.Repo.Holds.All(h => h.Seat == 1 && h.DepartureId == world.Departure1.Id)
            && new[] { first, second, third }.Select(a => a.IntentoId).Distinct().Count() == 3);

        var separated = world.Create();
        await separated.Buy(world.Svc(world.Departure1, 1, 2));
        await separated.Buy(world.Svc(world.Departure1, 3, 4));
        check("FAKE repo/REAL service: separated intervals [1,2) and [3,4) reuse the only seat", separated.Repo.Holds.Select(h => h.Seat).SequenceEqual([1, 1]));

        var wholeThenNone = world.Create();
        await wholeThenNone.Buy(world.Svc(world.Departure1, 1, 4));
        foreach (var (b, a) in new[] { (1, 2), (2, 3), (3, 4), (1, 3), (2, 4) })
            await Expect<AsientoNoDisponibleException>(() => wholeThenNone.Buy(world.Svc(world.Departure1, b, a)),
                $"FAKE repo/REAL service: the whole trip [1,4) blocks the single seat for contained [{b},{a})");
        check("FAKE repo/REAL service: rejected overlapping attempts left a single hold and one issued IC identity", wholeThenNone.Repo.Holds.Count == 1 && wholeThenNone.Repo.Counter == 1);
    }

    private static async Task OverlapAsync(GeneratedWorld world, Action<string, bool> check)
    {
        var inclusion = world.Create();
        await inclusion.Buy(world.Svc(world.Departure1, 2, 3));
        await Expect<AsientoNoDisponibleException>(() => inclusion.Buy(world.Svc(world.Departure1, 1, 4)), "FAKE repo/REAL service: inclusion, the outer [1,4) is refused while the inner [2,3) is held");
        await Expect<AsientoNoDisponibleException>(() => inclusion.Buy(world.Svc(world.Departure1, 2, 3)), "FAKE repo/REAL service: an identical interval is refused");

        var partial = world.Create();
        await partial.Buy(world.Svc(world.Departure1, 1, 3));
        await Expect<AsientoNoDisponibleException>(() => partial.Buy(world.Svc(world.Departure1, 2, 4)), "FAKE repo/REAL service: partial overlap [2,4) is refused while [1,3) is held");
        var reverse = world.Create();
        await reverse.Buy(world.Svc(world.Departure1, 2, 4));
        await Expect<AsientoNoDisponibleException>(() => reverse.Buy(world.Svc(world.Departure1, 1, 3)), "FAKE repo/REAL service: partial overlap [1,3) is refused while [2,4) is held");

        var twoSeats = world.Create(seats: 2);
        var one = await twoSeats.Buy(world.Svc(world.Departure1, 1, 3));
        var two = await twoSeats.Buy(world.Svc(world.Departure1, 2, 4));
        var seatsByAttempt = twoSeats.Repo.Holds.ToDictionary(h => h.AttemptId, h => h.Seat);
        check("FAKE repo/REAL service: overlapping intervals take different seats while seats remain", seatsByAttempt[one.IntentoId] == 1 && seatsByAttempt[two.IntentoId] == 2);
        await Expect<AsientoNoDisponibleException>(() => twoSeats.Buy(world.Svc(world.Departure1, 2, 3)), "FAKE repo/REAL service: a third overlapping interval is refused once both seats are held");
        var adjacentOnFreed = await twoSeats.Buy(world.Svc(world.Departure1, 3, 4));
        check("FAKE repo/REAL service: an adjacent interval [3,4) picks the lowest seat free for it (seat 1, whose [1,3) hold ends at stop 3)",
            twoSeats.Repo.Holds.Single(h => h.AttemptId == adjacentOnFreed.IntentoId).Seat == 1);

        var noTariff = world.Create(skipTariffFor: world.Svc(world.Departure1, 1, 2).TramoId);
        await Expect<ArgumentException>(() => noTariff.Buy(world.Svc(world.Departure1, 1, 2)), "REAL service: a generated pair-service whose tramo has no tarifa is not offered and cannot be bought");
        check("a refused unoffered service wrote nothing", noTariff.Repo.Holds.Count == 0 && noTariff.Repo.Counter == 0);
    }

    // Invalid intervals / stop pairs: the fake reimplements ValidarParadasServicioAsync + BloquearSalidaAsync; the real
    // repository path is only exercised in tests/MySqlPurchase.
    private static async Task InvalidIntervalsAsync(GeneratedWorld world, Action<string, bool> check)
    {
        var template = world.Svc(world.Departure1, 2, 3);
        var reversedTramo = new Tramo { OrigenId = world.StopAt(world.Departure1, 3), DestinoId = world.StopAt(world.Departure1, 2) };
        var reversed = Clone(template, reversedTramo.Id, world.Departure1.Id, 3, 2);
        var otherRoute = Clone(world.Svc(world.Departure1, 1, 2), world.Svc(world.Departure1, 1, 2).TramoId, world.Foreign.Id, 1, 2);
        var unknownDeparture = Clone(world.Svc(world.Departure1, 1, 2), world.Svc(world.Departure1, 1, 2).TramoId, "SA-missing", 1, 2);
        var noOrders = Clone(world.Svc(world.Departure1, 1, 2), world.Svc(world.Departure1, 1, 2).TramoId, world.Departure1.Id, null, null);
        var wrongPair = Clone(world.Svc(world.Departure1, 1, 3), world.Svc(world.Departure1, 1, 3).TramoId, world.Departure1.Id, 1, 2);
        var cases = new (string Name, Servicio Service)[]
        {
            ("boarding after alighting", reversed),
            ("stop pair of another route's departure", otherRoute),
            ("SalidaId of a departure that does not exist", unknownDeparture),
            ("missing boarding/alighting orders", noOrders),
            ("orders that map to a different stop pair than the tramo", wrongPair)
        };
        foreach (var (name, service) in cases)
        {
            var scenario = world.Create(extraServices: [service], extraTramos: [reversedTramo]);
            await Expect<AsientoNoDisponibleException>(() => scenario.Buy(service), $"FAKE repo/REAL service: invalid interval is rejected ({name})");
            check($"FAKE repo: rejected invalid interval ({name}) wrote no hold, attempt or IC identity",
                scenario.Repo.Holds.Count == 0 && scenario.Repo.AttemptIds.Count == 0 && scenario.Repo.Counter == 0);
            var valid = await scenario.Buy(world.Svc(world.Departure1, 1, 4));
            check($"FAKE repo: the seat stays free after an invalid interval ({name})", valid.IntentoId == "IC-1" && scenario.Repo.Holds.Single().Seat == 1);
        }
    }

    private static async Task DeparturesAsync(GeneratedWorld world, Action<string, bool> check)
    {
        var scenario = world.Create();
        var a = await scenario.Buy(world.Svc(world.Departure1, 1, 3));
        var b = await scenario.Buy(world.Svc(world.Departure2, 1, 3));
        check("FAKE repo/REAL service: the same interval on two departures of one route uses each Salida's own seat 1",
            scenario.Repo.Holds.Count == 2 && scenario.Repo.Holds.All(h => h.Seat == 1) && scenario.Repo.Holds.Select(h => h.DepartureId).Distinct().Count() == 2 && a.IntentoId != b.IntentoId);
        await Expect<AsientoNoDisponibleException>(() => scenario.Buy(world.Svc(world.Departure1, 2, 4)), "FAKE repo/REAL service: departure 1 stays full for an overlap while departure 2 is independent");
        var other = await scenario.Buy(world.Svc(world.Departure2, 3, 4));
        check("FAKE repo/REAL service: departure 2 still accepts its own adjacent interval", other.IntentoId == "IC-3");
    }

    // Concurrency in the FAKE (one semaphore): the contract is serializable seat allocation per Salida. The real
    // SELECT ... FOR UPDATE protection is exercised only by tests/MySqlPurchase.
    private static async Task ConcurrencyAsync(GeneratedWorld world, Action<string, bool> check)
    {
        var rounds = 0;
        var good = 0;
        for (var i = 0; i < 25; i++)
        {
            var scenario = world.Create();
            var results = await Task.WhenAll(
                Capture(() => scenario.Buy(world.Svc(world.Departure1, 1, 3))),
                Capture(() => scenario.Buy(world.Svc(world.Departure1, 2, 4))));
            rounds++;
            if (results.Count(r => r is IniciarIntentoCompraResponseDto) == 1 && results.Count(r => r is AsientoNoDisponibleException) == 1
                && scenario.Repo.Holds.Count == 1 && scenario.Repo.Counter == 1) good++;
        }
        check($"FAKE repo/REAL service: two concurrently requested attempts (serialized by the fake, not interleaved) on overlapping different intervals [1,3)/[2,4) with one seat: exactly one wins, the other gets the conflict ({good}/{rounds} rounds)", good == rounds);

        var many = world.Create();
        var all = await Task.WhenAll(new[] { (1, 3), (2, 4), (1, 4), (2, 3), (1, 3), (2, 4) }.Select(p => Capture(() => many.Buy(world.Svc(world.Departure1, p.Item1, p.Item2)))));
        check("FAKE repo/REAL service: six concurrently requested (fake-serialized) overlapping attempts with one seat produce exactly one winner and five conflicts",
            all.Count(r => r is IniciarIntentoCompraResponseDto) == 1 && all.Count(r => r is AsientoNoDisponibleException) == 5 && many.Repo.Holds.Count == 1);

        var coexist = world.Create();
        var compatible = await Task.WhenAll(new[] { (1, 2), (2, 3), (3, 4), (1, 2) }.Select(p => Capture(() => coexist.Buy(world.Svc(world.Departure1, p.Item1, p.Item2)))));
        check("FAKE repo/REAL service: concurrently requested (fake-serialized) adjacent intervals all reuse the seat; only the duplicate [1,2) loses",
            compatible.Count(r => r is IniciarIntentoCompraResponseDto) == 3 && compatible.Count(r => r is AsientoNoDisponibleException) == 1
            && coexist.Repo.Holds.All(h => h.Seat == 1) && coexist.Repo.Holds.Count == 3);

        var seats = world.Create(seats: 2);
        var twoWinners = await Task.WhenAll(new[] { (1, 3), (2, 4), (1, 4) }.Select(p => Capture(() => seats.Buy(world.Svc(world.Departure1, p.Item1, p.Item2)))));
        check("FAKE repo/REAL service: with two seats exactly two of three concurrently requested (fake-serialized) overlapping attempts win, on different seats",
            twoWinners.Count(r => r is IniciarIntentoCompraResponseDto) == 2 && seats.Repo.Holds.Select(h => h.Seat).Distinct().Count() == 2);
    }

    // Confirmation: REAL decision/issuance/occupancy code orchestrated by the FAKE (ConfirmationContract.cs).
    private static async Task ConfirmationAsync(GeneratedWorld world, Action<string, bool> check)
    {
        var scenario = world.Create(seats: 2);
        var attempt = await scenario.Buy(world.Svc(world.Departure1, 1, 3));
        scenario.Repo.ReservePayment(attempt.IntentoId, "PG-1");
        var issued = await scenario.Repo.ConfirmAsync(attempt.IntentoId, "PG-1", EstadoPago.Aprobado);
        check("FAKE orchestration/REAL policy+emission: an approved payment inside the hold issues one purchase with its ticket and an opaque QR",
            issued.Purchase is not null && issued.Tickets.Count == 1 && issued.Tickets[0].QrOpaco.Length == 64 && issued.Decision == DecisionConfirmacion.Confirmar);

        var counters = scenario.Repo.IssuanceCounters;
        var replay = await scenario.Repo.ConfirmAsync(attempt.IntentoId, "PG-1", EstadoPago.Aprobado);
        var parallel = await Task.WhenAll(scenario.Repo.ConfirmAsync(attempt.IntentoId, "PG-1", EstadoPago.Aprobado), scenario.Repo.ConfirmAsync(attempt.IntentoId, "PG-1", EstadoPago.Aprobado));
        check("FAKE orchestration: a lost response retried (sequential and parallel) returns the same purchase and ticket and issues nothing new",
            replay.Replayed && parallel.All(r => r.Replayed && r.Purchase!.Id == issued.Purchase!.Id && r.Tickets.Single().Id == issued.Tickets[0].Id && r.Tickets.Single().QrOpaco == issued.Tickets[0].QrOpaco)
            && scenario.Repo.Purchases.Count == 1 && scenario.Repo.Tickets.Count == 1 && scenario.Repo.IssuanceCounters == counters);

        scenario.Repo.ReservePayment(attempt.IntentoId, "PG-2");
        var second = await scenario.Repo.ConfirmAsync(attempt.IntentoId, "PG-2", EstadoPago.Aprobado);
        check("FAKE orchestration: a second approved payment for an already purchased attempt issues no second purchase or ticket and goes to refund follow-up",
            second.Purchase is null && second.RefundPending && scenario.Repo.Purchases.Count == 1 && scenario.Repo.Tickets.Count == 1);

        // Retried attempt creation is MVP-004 policy: a new IC with its own hold, never a second purchase.
        var retried = await scenario.Buy(world.Svc(world.Departure1, 1, 3));
        check("FAKE repo (MVP-004 policy, unchanged): retrying attempt creation makes a new attempt and hold but no purchase or ticket",
            retried.IntentoId != attempt.IntentoId && scenario.Repo.Purchases.Count == 1 && scenario.Repo.Tickets.Count == 1);

        // Confirmation revalidates inventory.
        var drift = world.Create(seats: 1);
        var held = await drift.Buy(world.Svc(world.Departure1, 1, 3));
        drift.Repo.ReservePayment(held.IntentoId, "PG-1");
        drift.Repo.InjectConfirmedTicket(world.Departure1.Id, 1, 2, 4);
        var conflicted = await drift.Repo.ConfirmAsync(held.IntentoId, "PG-1", EstadoPago.Aprobado);
        check("FAKE orchestration/REAL policy+predicate: a conflicting confirmed ticket appearing before confirmation makes it fail without a purchase (refund follow-up)",
            conflicted.Purchase is null && conflicted.RefundPending && conflicted.Decision == DecisionConfirmacion.SeguimientoDevolucion
            && drift.Repo.Purchases.Count == 0 && drift.Repo.IssuanceCounters == 0);

        var holdDrift = world.Create(seats: 1);
        var heldAgain = await holdDrift.Buy(world.Svc(world.Departure1, 1, 3));
        holdDrift.Repo.ReservePayment(heldAgain.IntentoId, "PG-1");
        holdDrift.Repo.InjectLiveHold(world.Departure1.Id, 1, 2, 4);
        var holdConflict = await holdDrift.Repo.ConfirmAsync(heldAgain.IntentoId, "PG-1", EstadoPago.Aprobado);
        check("FAKE orchestration: a conflicting live hold of another attempt makes confirmation fail without a purchase",
            holdConflict.Purchase is null && holdConflict.RefundPending && holdDrift.Repo.Purchases.Count == 0 && holdDrift.Repo.IssuanceCounters == 0);

        var adjacentDrift = world.Create(seats: 1);
        var heldAdjacent = await adjacentDrift.Buy(world.Svc(world.Departure1, 1, 3));
        adjacentDrift.Repo.ReservePayment(heldAdjacent.IntentoId, "PG-1");
        adjacentDrift.Repo.InjectConfirmedTicket(world.Departure1.Id, 1, 3, 4);
        var adjacentConfirm = await adjacentDrift.Repo.ConfirmAsync(heldAdjacent.IntentoId, "PG-1", EstadoPago.Aprobado);
        check("FAKE orchestration/REAL predicate: an adjacent confirmed ticket [3,4) does not block confirming [1,3)", adjacentConfirm.Purchase is not null);

        var otherDeparture = world.Create(seats: 1);
        var heldOther = await otherDeparture.Buy(world.Svc(world.Departure1, 1, 3));
        otherDeparture.Repo.ReservePayment(heldOther.IntentoId, "PG-1");
        otherDeparture.Repo.InjectConfirmedTicket(world.Departure2.Id, 1, 1, 4);
        check("FAKE orchestration/REAL predicate: a confirmed ticket on another departure does not block confirmation",
            (await otherDeparture.Repo.ConfirmAsync(heldOther.IntentoId, "PG-1", EstadoPago.Aprobado)).Purchase is not null);

        var late = world.Create(seats: 1);
        var lateAttempt = await late.Buy(world.Svc(world.Departure1, 1, 3));
        late.Repo.ReservePayment(lateAttempt.IntentoId, "PG-1");
        late.Clock.Advance(TimeSpan.FromMinutes(15));
        var lateResult = await late.Repo.ConfirmAsync(lateAttempt.IntentoId, "PG-1", EstadoPago.Aprobado);
        check("FAKE orchestration/REAL policy: approval at the original hold deadline issues nothing and schedules a refund",
            lateResult.Purchase is null && lateResult.RefundPending && late.Repo.Purchases.Count == 0);

        foreach (var state in new[] { EstadoPago.Pendiente, EstadoPago.Desconocido, EstadoPago.Rechazado })
        {
            var notApproved = world.Create(seats: 1);
            var notApprovedAttempt = await notApproved.Buy(world.Svc(world.Departure1, 1, 3));
            notApproved.Repo.ReservePayment(notApprovedAttempt.IntentoId, "PG-1");
            var result = await notApproved.Repo.ConfirmAsync(notApprovedAttempt.IntentoId, "PG-1", state);
            check($"FAKE orchestration/REAL policy: provider state {state} issues no purchase or ticket", result.Purchase is null && notApproved.Repo.Tickets.Count == 0);
        }

        // A confirmed ticket keeps blocking its interval after its hold expires; an adjacent interval is free.
        var kept = world.Create(seats: 1);
        var sold = await kept.Buy(world.Svc(world.Departure1, 1, 3));
        kept.Repo.ReservePayment(sold.IntentoId, "PG-1");
        await kept.Repo.ConfirmAsync(sold.IntentoId, "PG-1", EstadoPago.Aprobado);
        kept.Clock.Advance(TimeSpan.FromMinutes(16));
        await Expect<AsientoNoDisponibleException>(() => kept.Buy(world.Svc(world.Departure1, 2, 4)), "FAKE repo/REAL predicate: a confirmed ticket still blocks an overlapping interval after its hold expired");
        var after = await kept.Buy(world.Svc(world.Departure1, 3, 4));
        check("FAKE repo/REAL predicate: the adjacent interval [3,4) reuses the confirmed seat after hold expiry", kept.Repo.Holds.Single(h => h.AttemptId == after.IntentoId).Seat == 1);
    }

    private static async Task<object> Capture(Func<Task<IniciarIntentoCompraResponseDto>> action)
    {
        try { return await action(); }
        catch (Exception exception) { return exception; }
    }

    private static async Task Expect<TException>(Func<Task> action, string name) where TException : Exception
    {
        try { await action(); _check(name, false); }
        catch (TException) { _check(name, true); }
        catch { _check(name, false); }
    }

    private static Servicio Clone(Servicio source, string tramoId, string? departureId, int? boarding, int? alighting) => new()
    {
        Id = Guid.NewGuid().ToString("D"), TramoId = tramoId, Salida = source.Salida, Llegada = source.Llegada, Capacidad = source.Capacidad,
        PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica, SalidaCatalogoId = source.SalidaCatalogoId, SalidaId = departureId,
        OrdenEmbarque = boarding, OrdenDesembarque = alighting
    };

    private static TramoIntentoCompra Selection(string attemptId, string departureId, int seat, int boarding, int alighting) => new()
    {
        IntentoId = attemptId, Orden = 1, ServicioId = "svc", TramoId = "tramo", OrigenId = "o", OrigenNombre = "o", DestinoId = "d", DestinoNombre = "d",
        PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica, NumeroAsiento = seat, SalidaId = departureId,
        OrdenEmbarque = boarding, OrdenDesembarque = alighting
    };
}

// A tiny world made by the REAL generator from the published catalog: one route (Nueva Palmira–Colonia, 4 stops) on
// Monday 2026-11-09 gives two departures of six pair-services each, plus a departure of the opposite route.
internal sealed class GeneratedWorld
{
    private static readonly DateOnly Monday = new(2026, 11, 9);
    public required Salida Departure1 { get; init; }
    public required Salida Departure2 { get; init; }
    public required Salida Foreign { get; init; }
    public required List<Servicio> Services { get; init; }
    public required List<Tramo> Tramos { get; init; }
    // Tarifas estimadas que crea el propio generador (FIN-017 T5), una por tramo con servicios.
    public required List<Tarifa> Tarifas { get; init; }
    public required List<ParadaSalida> Stops { get; init; }
    public required List<Parada> Paradas { get; init; }
    public int StopCount => Stops.Count(s => s.SalidaId == Departure1.Id);

    public static async Task<GeneratedWorld> BuildAsync(string json)
    {
        var seeded = API_Berruti.Data.Catalogo.HorariosPublicados.Construir(API_Berruti.Data.Catalogo.HorariosPublicados.Leer(json), []);
        var data = new DatosCatalogo(seeded.Bloques, seeded.Rutas, seeded.ParadasRuta, seeded.Salidas, seeded.Horas, seeded.ParadasNuevas, seeded.Feriados, seeded.Excepciones);
        var repository = new GenerationMemory();
        await new GeneracionServiciosService(new CatalogMemory(data), repository).GenerarAsync(new GenerarServiciosDto { Desde = Monday, Hasta = Monday });
        var routeOf = data.Salidas.ToDictionary(s => s.Id, s => data.Rutas.Single(r => r.Id == s.RutaId).Clave);
        bool Full(Salida departure) => repository.Servicios.Count(s => s.SalidaId == departure.Id) == 6;
        var forward = repository.Salidas.Where(s => routeOf[s.SalidaCatalogoId!] == "NP-COL" && Full(s)).Take(2).ToList();
        var foreign = repository.Salidas.First(s => routeOf[s.SalidaCatalogoId!] == "COL-NP" && repository.Servicios.Any(x => x.SalidaId == s.Id));
        return new GeneratedWorld
        {
            Departure1 = forward[0], Departure2 = forward[1], Foreign = foreign,
            Services = repository.Servicios, Tramos = repository.Tramos, Tarifas = repository.Tarifas, Stops = repository.Paradas, Paradas = seeded.ParadasNuevas
        };
    }

    public Servicio Svc(Salida departure, int boarding, int alighting) =>
        Services.Single(s => s.SalidaId == departure.Id && s.OrdenEmbarque == boarding && s.OrdenDesembarque == alighting);

    public string StopAt(Salida departure, int order) => Stops.Single(s => s.SalidaId == departure.Id && s.Orden == order).ParadaId;

    public Scenario Create(int seats = 1, IEnumerable<Servicio>? extraServices = null, IEnumerable<Tramo>? extraTramos = null, string? skipTariffFor = null)
    {
        var clock = new ControlledClock(new DateTime(2026, 11, 8, 12, 0, 0, DateTimeKind.Utc));
        var repo = new TransactionContractRepository(clock);
        repo.AddUser("passenger-public", "US-1");
        var tramos = Tramos.Concat(extraTramos ?? []).ToDictionary(t => t.Id);
        var services = Services.Concat(extraServices ?? []).ToList();
        foreach (var service in services)
            repo.AddService(service, tramos[service.TramoId].OrigenId, tramos[service.TramoId].DestinoId);
        foreach (var departure in new[] { Departure1, Departure2, Foreign })
        {
            repo.AddInventory(departure.Id, Enumerable.Range(1, seats).ToArray());
            foreach (var stop in Stops.Where(s => s.SalidaId == departure.Id)) repo.AddStop(departure.Id, stop.Orden, stop.ParadaId);
        }
        var day = Monday.ToDateTime(TimeOnly.MinValue);
        // The generator already created an estimated tarifa for every generated tramo; dropping the one for skipTariffFor
        // leaves that tramo without tarifa. Only tramos the generator did not make (extraTramos) get a seeded tarifa.
        var generated = Tramos.Select(t => t.Id).ToHashSet();
        var tariffs = Tarifas.Where(t => t.TramoId != skipTariffFor).ToList();
        tariffs.AddRange((extraTramos ?? []).Where(t => !generated.Contains(t.Id) && t.Id != skipTariffFor)
            .Select((t, index) => new Tarifa { TramoId = t.Id, Importe = 50m + index, VigenteDesde = day, VigenteHasta = day.AddYears(1) }));
        var search = new ItinerariosService(new SearchMemory(Paradas, tramos.Values.ToList(), services, tariffs), clock, new API_Berruti.Services.Location.ParametrosUbicacion { ZonaHoraria = TimeZoneInfo.FindSystemTimeZoneById("America/Montevideo") });
        return new Scenario(clock, repo, new IntentosCompraService(repo, search, clock, new API_Berruti.Services.Location.ParametrosUbicacion { ZonaHoraria = TimeZoneInfo.FindSystemTimeZoneById("America/Montevideo") }));
    }
}

internal sealed class Scenario(ControlledClock clock, TransactionContractRepository repo, IntentosCompraService service)
{
    public ControlledClock Clock => clock;
    public TransactionContractRepository Repo => repo;
    public async Task<IniciarIntentoCompraResponseDto> Buy(Servicio selected) =>
        (await service.CrearAsync("passenger-public", PurchaseFixtures.Request((1, selected.Id)))).Intento;
}

internal sealed class CatalogMemory(DatosCatalogo data) : ICatalogoRepository
{
    public Task<DatosCatalogo> ObtenerAsync() => Task.FromResult(data);
}

internal sealed class SearchMemory(List<Parada> paradas, List<Tramo> tramos, List<Servicio> servicios, List<Tarifa> tarifas) : IBusquedaItinerariosRepository
{
    public Task<List<Parada>> ListarParadasAsync() => Task.FromResult(paradas.ToList());
    public Task<List<Tramo>> ListarTramosAsync() => Task.FromResult(tramos.ToList());
    public Task<List<Servicio>> ListarServiciosAsync(DateTime desde, DateTime hasta) =>
        Task.FromResult(servicios.Where(s => s.Salida >= desde && s.Salida < hasta).ToList());
    public Task<List<Tarifa>> ListarTarifasVigentesAsync(DateTime dia) =>
        Task.FromResult(tarifas.Where(t => t.VigenteDesde <= dia && t.VigenteHasta >= dia).ToList());
}

internal sealed class GenerationMemory : IGeneracionServiciosRepository
{
    public List<Tramo> Tramos { get; } = [];
    public List<Tarifa> Tarifas { get; } = [];
    public List<Servicio> Servicios { get; } = [];
    public List<Salida> Salidas { get; } = [];
    public List<ParadaSalida> Paradas { get; } = [];
    public List<AsientoSalida> Asientos { get; } = [];
    private int _last = 1;

    public Task<List<Tramo>> ListarTramosAsync() => Task.FromResult(Tramos.ToList());
    public Task<List<Vehiculo>> ListarVehiculosAsync() => Task.FromResult(Vehiculo.Academicos.ToList());
    public Task<List<Tarifa>> ListarTarifasAsync() => Task.FromResult(Tarifas.ToList());
    public Task<List<Salida>> ListarSalidasGeneradasAsync(DateOnly desde, DateOnly hasta) =>
        Task.FromResult(Salidas.Where(s => s.SalidaCatalogoId != null && s.Fecha >= desde && s.Fecha <= hasta).ToList());
    public Task<List<Servicio>> ListarGeneradosAsync(DateTime desde, DateTime hasta) =>
        Task.FromResult(Servicios.Where(s => s.SalidaCatalogoId != null && s.Salida >= desde && s.Salida < hasta).ToList());
    public Task GuardarAsync(IReadOnlyList<Tramo> tramosNuevos, IReadOnlyList<Tarifa> tarifasNuevas, IReadOnlyList<PlanSalida> salidasNuevas, IReadOnlyList<Servicio> serviciosEnSalidasExistentes,
        string? actorIdentificadorPublico, DateTime fechaUtc)
    {
        var ids = IdsSalida.Reservar(_last, salidasNuevas.Count);
        _last += salidasNuevas.Count;
        Tramos.AddRange(tramosNuevos);
        Tarifas.AddRange(tarifasNuevas);
        for (var i = 0; i < salidasNuevas.Count; i++)
        {
            salidasNuevas[i].AsignarId(ids[i]);
            Salidas.Add(salidasNuevas[i].Salida);
            Paradas.AddRange(salidasNuevas[i].Paradas);
            Asientos.AddRange(salidasNuevas[i].Asientos);
            Servicios.AddRange(salidasNuevas[i].Servicios);
        }
        Servicios.AddRange(serviciosEnSalidasExistentes);
        return Task.CompletedTask;
    }
}
