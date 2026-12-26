# FIN-045 — Counter ticket sales at the agency

Backlog tasks FIN-045 and FIN-045-01..06 (`docs/tasks.json`), one branch and PR per child. FIN-045-01 is in progress: FIN-043 and FIN-044 are merged, and Diego chose to start it while FIN-044 still lacks its Mobile device walkthrough (L8).
Nobody has contacted the company; no requirement here is ordered or validated by Berrutti.

## Specs

- S1 Goal: «nuevas implementaciones que quiero hacer para llevar este software a ser vendible a la empresa berrruti»
- S2 Scope and order, approved with «si»: «1. Venta en efectivo con ticket impreso, sin datos obligatorios 2. Anulación 3. Cierre de caja 4. Reporte de ventas». Phone reservations stay out until a meeting with Berrutti.
- S3 Passenger data: «Nada obligatorio; nombre y contacto opcionales».
- S4 Payment: «Solo efectivo». Cash gets its own path: no Mercado Pago call, and the web rules in `EmisionCompra.Preparar` (approved payment with provider order) are not weakened.
- S5 Delivery: «Impreso desde el navegador», with a one-use QR per leg.
- S6 Same seat inventory as online: reuse the `intento_compra`/`salida` row locks, `OcupacionAsientosCompra` and the emission rules; live web holds are respected; the sale is idempotent.
- S7 Seller: the sale records who sold, at which agency and with which payment method.
- S8 Cancellation: ticket voided, seat released, cash return recorded. No Mercado Pago call.
- S9 Closing: at end of shift the seller sees how many tickets were sold and how much cash there must be, net of cancellations.
- S10 Report: the administrator sees web sales versus agency sales and how full the buses are.
- S11 Email: a counter sale or its cancellation writes no `correo_saliente` row, even with a contact given (optional, unverified, not necessarily an email; the FIN-043 recipient comes from the buyer's account).
- S12 (D1, D3) Cancellation window and unit: «Hasta que salga el ómnibus», that is, before the first leg departs (Uruguay time). «Nunca si algún ticket de la venta ya fue usado. Se anula la venta completa, no un tramo suelto.»
- S13 (D2) Who cancels: «Vendedor de esa agencia o administrador».
- S14 (D4) No starting cash: «No, solo se cuenta lo vendido»; «El cierre dice: ventas menos devoluciones desde el cierre anterior. Más simple.»
- S15 (D14) Refunded web purchases: «Sí, liberar el asiento también en la web». One occupancy rule for every voided ticket (counter cancellation or payment `Devuelto`); `DevolucionPendiente` still occupies. It changes current web behavior.
- S16 (D10) Agencies: each seller belongs to «una sola agencia». There can be several agencies; their real number is unknown and is just data.
- S17 (D11) Administrators do not sell: «administrador no venda», they only manage and cancel. The role name `Vendedor` is a technical choice consistent with the existing roles.

## Code facts that shape the work

Paths under `src/Api/API-Berruti/API-Berruti`.

- Roles are only `Pasajero`, `Cobrador`, `Administrador` (`DTOs/Authentication/AuthenticationRoles.cs`, plus check `ck_rol_nombre`); one role per account (`ux_usuario_rol_usuario_id`). Purchase and payment controllers require `Pasajero`.
- `IntentoCompra.UsuarioId` is required and drives «Mis compras» and the email recipient. How a sale without a passenger account is modelled is a design task of FIN-045-02.
- `ConfirmacionesCompraRepository.ConciliarAsync` locks `intento_compra` and `salida` rows, rechecks availability, emits and records the email.
- A voided ticket today means `pago.estado = 'Devuelto'` (FIN-013; validation and `TicketRegistro.PagoDevuelto`).
- `OcupacionAsientosCompra.TicketsConfirmados` does not filter voided payments, so a voided ticket still occupies its seat. S8 needs that changed for every caller: availability, seat map, departures, hold and confirmation.
- `hold_asiento` rows outlive confirmation until `HoldVenceUtc`, so S15 must also stop a voided sale's unexpired hold from blocking its seat.
- Known limitation, out of scope: public ids stop at 50,000 per prefix (`Services/Identifiers/Correlativo.cs`, `ck_contador_rango`, id checks); web and counter sales share `CO-`, `CS-`, `TI-`, `PG-` and `IC-`.

## Tasks

- [x] T1a FIN-045-01 [S7, S16, S17] API: `Vendedor` role, agencies, one-agency link, audit — gentle-ai-worker — commit: f66d853
- [x] T1b FIN-045-01 [S16, S17] Web: agency and seller administration — implemented, checks and local walkthrough passed (L10) — gentle-ai-worker — commit: 1e59e4e, 668f8ee
- [x] T2 FIN-045-01 [S7, S16, S17] Independent verification: authorization, one agency per seller — gentle-ai-verify — commit: n/a (no commit)
- T3 FIN-045-02 [S3, S4, S6, S7, S11, S17] Cash sale API, migration, tests, docs — gentle-ai-worker — commit: pending
- T4 FIN-045-02 [S4, S6, S17] Independent verification: last-seat concurrency, idempotency, authorization — gentle-ai-verify — commit: n/a
- T5 FIN-045-03 [S3, S5, S6] Web counter sale and printable QR ticket — gentle-ai-worker — commit: pending
- T6 FIN-045-04 [S8, S11-S13, S15] Whole-sale cancellation API and Web; seat release for voided tickets, including refunded web purchases — gentle-ai-worker — commit: pending
- T7 FIN-045-04 [S8, S12, S13, S15] Independent verification: validation race, double cancellation, seat release and resale races, web-refund regression, authorization — gentle-ai-verify — commit: n/a
- T8 FIN-045-05 [S9, S14] Cash closing API and Web — gentle-ai-worker — commit: pending
- T9 FIN-045-05 [S9, S14] Independent verification: totals, concurrent sales while closing, authorization — gentle-ai-verify — commit: n/a
- T10 FIN-045-06 [S10] Sales and occupancy report API and Web — gentle-ai-worker — commit: pending
- T11 FIN-045 [S1-S17] Independent verification of the parent's criteria before closing — gentle-ai-verify — commit: n/a

## Open decisions

D1-D4, D10, D11 and D14 are decided (S12-S17). D15 no longer applies (L9). None of the following is approved; each «Proposal» is pending Diego.

- D5 Which closing absorbs a return for a sale made by another seller? Also unresolved: an administrator, who has no cash closing, hands back the cash. Proposal for the first case: the closing of whoever hands back the cash; no proposal for the administrator case. (A seller returning their own earlier sale counts in their next closing, S14.)
- D6 Printer format (A4 or thermal roll, width) and reprinting. Proposal: browser print layout, one ticket per leg, reprint with the same QR.
- D7 The printed ticket is not a fiscal document; invoicing is unresolved. Proposal: print a legend saying so.
- D8 Counter sale cutoff relative to departure. Proposal: same as the Web (departed services are not offered).
- D9 Counter price. Proposal: same tariff as the Web, no discounts.
- D12 Format, retention and visibility of the optional name and contact. Proposal: free text, visible to seller and administrator only.
- D13 Occupancy metric (per departure with segmented seats) and report periods. No proposal yet.

No open decision blocks FIN-045-04 (it records who returned the cash; D5 decides the closing). D5 blocks FIN-045-05; D13 blocks the occupancy part of FIN-045-06; D6-D9 affect FIN-045-02/03; no open product decision blocks FIN-045-01, whose completion still waits for FIN-044 to be done.

## Log

- L1 (Diego): «En otra sesión estamos haciendo el tema de correos, es parte de nuevas implementaciones que quiero hacer para llevar este software a ser vendible a la empresa berrruti»
- L2 (Diego): «no hablé con nadie, pero me interesa tener eso armado, y veo bastante viable el punto 2» (point 2 = selling at the agency against the same seat inventory as online).
- L3 (Diego, choices): passenger data = «Nada obligatorio; nombre y contacto opcionales»; payment = «Solo efectivo»; delivery = «Impreso desde el navegador».
- L4 (Diego): «si» to «1. Venta en efectivo con ticket impreso, sin datos obligatorios 2. Anulación 3. Cierre de caja 4. Reporte de ventas». Explained to him as in S8-S10; phone reservations out until a meeting with Berrutti; the first slice also records seller, agency and payment method.
- L5 (planning, 2026-12-23): backlog entries FIN-045 and children created; code facts read from source, no tests or builds run.
- L6 (Diego, answers):
  - «Un pasajero compró en el mostrador y se arrepiente. ¿Hasta cuándo se puede anular la venta y devolverle la plata?» → «Hasta que salga el ómnibus (recomendado)». Option text: «Nunca si algún ticket de la venta ya fue usado. Se anula la venta completa, no un tramo suelto.»
  - «Anular implica sacar plata de la caja. ¿Quién puede hacerlo?» → «Vendedor de esa agencia o administrador»
  - «Al empezar el turno, ¿el vendedor registra con cuánta plata para dar cambio arranca?» → «No, solo se cuenta lo vendido (recomendado)». Option text: «El cierre dice: ventas menos devoluciones desde el cierre anterior. Más simple.»
  - On refunded web purchases still occupying the seat → «Sí, liberar el asiento también en la web»
- L7 (Diego): «si» to «¿Te cierran las dos reglas: una agencia por vendedor y que el administrador no venda?» (proposed to him as: each seller belongs to «una sola agencia» and the «administrador no venda», only manages and cancels).
- L8 (Diego, choice, 2026-12-26): «Venta en agencia, FIN-045-01 (recomendado)»: start FIN-045-01 while FIN-044 (merged, PRs #243/#244) still lacks its Mobile device walkthrough. Neither FIN-045 nor FIN-045-01 can be done until FIN-044 is.
- L9 (2026-12-26): D15 resolved: course/team approval no longer applies under the current AGENTS.md rules (PR #249).
- L10 (2026-12-26, T1b): Web adds the `Vendedor` role, `/admin/agencias`, the agency link in `/admin/usuarios`, `/mostrador` and the API `mensaje` on JSON 409. RED: WebAuthentication 357/408 (exit 1) and AuthenticationContracts 97/98 before implementing. GREEN: WebAuthentication 408/408, AuthenticationContracts 98/98, AdministrativeDirectory, AdministrativeRoles, WebAbonos 43/43, WebAssistant 68/68, WebMap 14/14, WebMisCompras 30/30, WebPurchase 305/305, WebVehicles 22/22, Web build 0 warnings. Walkthrough (headless Edge, local API, disposable MySQL 26.7, `Api__BaseUrl=https://localhost:7053/`): two agencies, duplicate name, rename, assign Vendedor, seller without agency, link, replace, role change with warning, revoked seller, anonymous access; no console errors, no page overflow at 390 px (the users table scrolls inside its card). Mobile is unchanged and rejects a `Vendedor` login as «Respuesta inválida del servidor. Reintentá.». Found, not fixed: `tests/OperationalAdministration` does not compile since f66d853 (its csproj links `Controllers/Operational/*.cs` without `DTOs/Administration`).
- L11 (Diego, choice, 2026-12-26): «Sí: cambiar el rol cierra sus sesiones (recomendado)». Option text: «Reutiliza lo que ya hace el cambio de contraseña: la cuenta tiene que volver a ingresar y toma el rol nuevo. No agrega consultas ni migraciones, y va en este mismo PR.»
- L12 (2026-12-26, T2): independent verification of the API passed with findings: non-ASCII ids answered 500, agency names with no visible character were accepted, the `Down` comment omitted the data loss, unauthenticated actions were not covered, and the 2027 seed could half-commit (pre-existing). Fixed with L11 on the same branch. Also found while fixing: `GuardarConAuditoriaAsync` could commit a change without its audit row, and `MySqlPurchase --run` had failed since the `Vendedor` role was added (no probe route for it).
- L13 (2026-12-26): RED before the fixes: WebAuthentication 408/410; CounterAuthorization `--migrate` 6/8 and `--run` 70/88; MySqlAdministration stopped at the credential version; the agency rename trigger case 87/88 before the helper fix. GREEN on disposable MySQL 26.7: `--migrate` 8/8, `--run` 88/88, MySqlAdministration 125 PASS, MySqlPurchase 594 PASS, MySqlAbonos 126 PASS.
- L14 (2026-12-26, T2 second round): PASS on 668f8ee (72 protected routes reject the old token; 60/60 simultaneous resets and role changes keep both increments; six mutations detected; the real Railway database is unverified). Four low findings, fixed after it: a retry could send a choice that had since changed; no deterministic test for the increment under the lock (now `(l2)` in `MySqlAdministration`, which failed with the increment written from a version read before the lock); the top bar kept the administrator links after the own role change; the last-administrator 409 had no body.
