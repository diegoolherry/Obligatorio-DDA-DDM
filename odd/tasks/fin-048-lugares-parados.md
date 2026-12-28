# FIN-048 — Standing places when no seat remains

Backlog tasks FIN-048 and FIN-048-01..03 (`docs/tasks.json`), one branch and PR per child. All are pending. The FIN-048-01 branch, `feat/fin-048-01-lugares-parados`, is stacked on the FIN-047 branch. FIN-045-03 (counter sale Web) depends on FIN-048-01 (`odd/tasks/fin-045-venta-agencia.md`).

## Specs

- S1 Request: «si no hay acientos disponibles, el vendedor le dice, que no hay asientos disponibles q le toca ir parado.»
- S2 Trips, «En todos, cuando no quedan asientos (recomendado)»: «También en los de asiento numerado: al ocuparse todos, se venden lugares parados hasta el máximo que ponga el administrador. El ticket dice «Va parado» en lugar del asiento.»
- S3 Where sold, «También en la Web y Mobile»: «El pasajero ve el aviso y tiene que aceptarlo antes de pagar.»
- S4 Maximum, «En cada ómnibus (recomendado)»: «Se carga una vez por vehículo y vale para todos sus viajes. El sistema controla que en ningún tramo vayan más parados que ese número.» It supersedes the earlier «Lo configura el administrador (recomendado)»: «Un número de parados por servicio, que arranca en 0». Since S10, «vehículo» here means the vehicle model.
- S5 Price, «Lo mismo que sentado (recomendado)»: «Es la tarifa del tramo, sin cambios.»
- S6 Freed seat, «El asiento vuelve a la venta (recomendado)»: «El pasaje parado queda como está. A bordo puede sentarse si hay lugar, pero el sistema no le asigna asiento.»
- S10 Where the maximum is loaded, «Por modelo, en los 4 que ya existen (recomendado)» — "Por ejemplo: el de 42 asientos admite 10 parados. Vale para todas las salidas con ese modelo. Es lo más rápido y después se puede pasar a ómnibus reales."

Told to Diego without objection (communicated, not chosen by him):

- S7 Abono holders do not count toward seats or standing places.
- S8 Trips without an assigned vehicle sell up to their own capacity, with no standing places.
- S9 Standing is sold only when no seat remains.

## Code facts that shape the work

Paths under `src/Api/API-Berruti/API-Berruti`. Read from source; no tests or builds run.

- No sales code reads `servicio.capacidad`; it is written by the service CRUD, catalog generation and vehicle change. S8 is therefore a new limit.
- Several `servicio` rows share one `salida` and overlap by stop interval (`orden_embarque`, `orden_desembarque`).
- Trips without numbered seats are `PoliticaAsiento.SinAsiento` services; they have no `salida` in the demo data, and so no vehicle.
- `ck_tramo_intento_asiento` requires seat, `salida_id` and both stop orders all null or all set. `hold_asiento` requires a seat (`numero_asiento >= 1`). A standing place fits neither today.
- `EmisionCompra` rejects an `AsignacionAutomatica` leg without a seat.
- Confirmation (`ConfirmacionesCompraRepository`) compares the frozen `salida_id` and orders with the service's, locks `salida` only for seated legs, and skips the hold and occupancy recheck for null seats (service, route and stops are still checked). A standing leg stored with the current nulls would fail that comparison and end in `DevolucionPendiente`.
- `SinAsiento` sales lock no departure; web creation and counter sale are serialized only by the `IC-` counter, which confirmation does not take.
- Vehicle change (`SalidasRepository.ReasignarVehiculoAsync`) rewrites `capacidad` and ignores null seats.
- There is no vehicle create or edit administration in API or Web; only listing and per-departure reassignment exist (`SalidasController`, Web `AdministracionOperativa`). `vehiculo` holds four seeded academic records, one per configuration (22, 28, 42, 46 seats; `ck_vehiculo_asientos`), shared by every departure that uses that configuration.
- `TicketsConfirmados` does not filter refunded payments (FIN-045-04 changes that).
- Web and Mobile have no «Completo» state; they only say no seat can be chosen and offer automatic assignment.
- Installed APKs: the offline ticket cache (`Mobile/src/services/Tickets/TicketsCache.ts`) rejects a ticket with unknown keys and any `politicaAsiento` other than `sinAsiento` or `asignacionAutomatica`. A new ticket field or policy value would stop old APKs from saving tickets offline.

### Technical choices (not Diego's)

- Acceptance covers the whole purchase and names each standing leg.
- If the last seat goes between display and reservation, nothing is reserved as standing until the passenger or seller accepts explicitly.
- A passenger cannot choose to stand while a seat covers the whole leg.
- Seats and standing places are limited per bus segment between consecutive stops.
- A live web reservation of a standing place counts like a seat hold and is released the same way.
- Refunded tickets follow the same occupancy rule as seats (unchanged until FIN-045-04, which must then free standing places too).
- The collector's validation shows that the passenger travels standing.

## Tasks

- T1 FIN-048-01 [S2-S9] API: maximum per vehicle, standing places in reservation, confirmation, counter sale and tickets, capacity limit without numbered seats, availability for clients, migration, tests, docs — gentle-ai-worker — commit: 13dff56
- T2 FIN-048-01 [S2, S4, S9] Independent verification: authorization, limits per segment, web/counter/confirmation races, idempotency, payments, migration (risk: security, payments and persisted data or migrations, concurrency) — gentle-ai-verify — commit: n/a — done: PASS
- T3 FIN-048-02 [S2-S6, S9] Web vehicles screen, notice and acceptance, «Va parado», «Completo» — gentle-ai-worker — commit: 517ce08, 8677d25 and the findings commit
- T4 FIN-048-02 [S3, S9] Independent verification: acceptance before paying, administrator-only screen — gentle-ai-verify — commit: n/a
- T5 FIN-048-03 [S3, S6, S9] Mobile notice and acceptance, «Va parado», offline cache, collector validation — gentle-ai-worker — commit: pending
- T6 FIN-048-03 [S3, S9] Independent verification: acceptance before paying, installed APK compatibility — gentle-ai-verify — commit: n/a

## Open decisions

None. D1 (what «cada ómnibus» means) was decided as S10.

## Log

- L1 (Diego, 2026-12-26): «si no hay acientos disponibles, el vendedor le dice, que no hay asientos disponibles q le toca ir parado.»
- L2 (Diego, choices, 2026-12-26): trips = «En todos, cuando no quedan asientos (recomendado)»; where sold = «También en la Web y Mobile»; price = «Lo mismo que sentado (recomendado)»; freed seat = «El asiento vuelve a la venta (recomendado)». Option texts in S2, S3, S5, S6.
- L3 (Diego, choices, 2026-12-26): maximum first = «Lo configura el administrador (recomendado)», superseded by «En cada ómnibus (recomendado)» (S4).
- L4 (2026-12-26): S7-S9 communicated to Diego without objection.
- L5 (planning, 2026-12-26): backlog entries FIN-048 and children created; FIN-045-03 now depends on FIN-048-01. Code facts read from source.
- L6 (Diego, choice, 2026-12-26): D1 = «Por modelo, en los 4 que ya existen (recomendado)» — "Por ejemplo: el de 42 asientos admite 10 parados. Vale para todas las salidas con ese modelo. Es lo más rápido y después se puede pasar a ómnibus reales." Moved to S10.
- L7 (implementation, 2026-12-27, FIN-048-01): standing leg = `tramo_intento_compra.parado` (no separate hold table); `limite_reservado` keeps live reservations payable after the maximum is lowered; upper bound of the maximum 50 (technical). Acceptance is consent: with a free seat the passenger is seated even if it was sent. Services without numbered seats are limited by `capacidad`, with or without a vehicle, and never sell standing.
- L8 (2026-12-27, T2): independent verification of 13dff56 PASSED every item with no code fix needed (5,003 random-operation checks, 375 race checks, 58 earlier-reservation checks). Test and documentation gaps closed afterwards: StandingPlaces 152/152, five guard mutations each caught. Diego's approval pending.
- L9 (implementation, 2026-12-27, FIN-048-02): the four-model maximum is a section of /admin/operativa (no new menu entry). Parent clarification to keep Web and Mobile equal: a full seat map without search `soloParados` only says no seats remain and the first request carries no `aceptaParados`; `409 requiereViajarParado` shows the notice, any other 409 means no places. Web suites passed and a headless Edge walkthrough ran with a disposable MySQL and an in-process fake payment provider. T4 and Diego's approval pending.
- L10 (2026-12-27, FIN-048-02, both clients): a standing leg the notice never named needs its own acceptance before paying; a resumed purchase without a payment asks for every standing leg, and one with a started payment does not ask. The payment handler refuses a missing acceptance. A label margin keeps the floating assistant button off the checkbox. WebPurchase 383/383; walkthrough repeated.
- L11 (2026-12-27, FIN-048-02, T4): independent verification of 8677d25 found one blocking case and low ones. L10 rule «a resumed purchase with a started payment does not ask» is superseded: after a rejected payment it could start a new payment for a leg never accepted here. Now every new payment needs every standing leg accepted in this flow; verifying a started payment or opening its checkout asks nothing (Mobile gets the same rule). Also fixed: full leg mentioned on an ordinary 409 with a seat chosen elsewhere (without claiming no places), box cleared on reopen, no `aceptaParados` while another full leg is unnamed, bounded 409 legs, focus on the notice after loading seats. Verifier tests added; WebPurchase 429/429. Advisory left as is: two administrators saving the same maximum overwrite each other (last write wins). Diego's approval pending.
