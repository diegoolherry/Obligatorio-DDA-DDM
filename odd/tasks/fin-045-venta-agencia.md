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
- S18 (D9) Counter price, «El mismo que en la Web (recomendado)»: «Lo calcula el servidor con la tarifa vigente. Sin descuentos ni cambios a mano.»
- S19 (D8) Counter cutoff, «Hasta la hora de salida, como en la Web (recomendado)»: «Un servicio que ya salió no se ofrece.»
- S20 (D12) Optional name and contact, «Vendedores de esa agencia y admin (recomendado)»: «Texto libre. El cobrador no los ve y no se imprimen en el ticket.»
- S21 (D6, D7) Printing, «Que sirva para A4 y rollo térmico (recomendado)»: «Un ticket por tramo, angosto para que entre en un rollo de 80 mm. Se puede reimprimir con el mismo QR y lleva la leyenda «No es un comprobante fiscal».»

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
- [x] T3 FIN-045-02 [S3, S4, S6, S7, S11, S17] Cash sale API, migration, tests, docs — gentle-ai-worker — commit: d6f4358
- [x] T4 FIN-045-02 [S4, S6, S17] Independent verification: last-seat concurrency, idempotency, authorization — gentle-ai-verify — commit: n/a
- [x] T5 FIN-045-03 [S3, S5, S6, S18-S21] Web counter sale and printable QR ticket: implemented, checks and local walkthrough passed (L20); independent verification of 961c41e failed, fixed and rechecked (L21, L22) — gentle-ai-worker — commit: a222c4f, 14a8152, this commit
- T6 FIN-045-04 [S8, S11-S13, S15] Whole-sale cancellation API and Web; seat release for voided tickets, including refunded web purchases — gentle-ai-worker — commit: pending
- T7 FIN-045-04 [S8, S12, S13, S15] Independent verification: validation race, double cancellation, seat release and resale races, web-refund regression, authorization — gentle-ai-verify — commit: n/a
- T8 FIN-045-05 [S9, S14] Cash closing API and Web — gentle-ai-worker — commit: pending
- T9 FIN-045-05 [S9, S14] Independent verification: totals, concurrent sales while closing, authorization — gentle-ai-verify — commit: n/a
- T10 FIN-045-06 [S10] Sales and occupancy report API and Web — gentle-ai-worker — commit: pending
- T11 FIN-045 [S1-S17] Independent verification of the parent's criteria before closing — gentle-ai-verify — commit: n/a

## Open decisions

D1-D4, D6-D12 and D14 are decided (S12-S21). D15 no longer applies (L9). None of the following is approved; each «Proposal» is pending Diego.

- D5 Which closing absorbs a return for a sale made by another seller? Also unresolved: an administrator, who has no cash closing, hands back the cash. Proposal for the first case: the closing of whoever hands back the cash; no proposal for the administrator case. (A seller returning their own earlier sale counts in their next closing, S14.)
- D13 Occupancy metric (per departure with segmented seats) and report periods. No proposal yet.

No open decision blocks FIN-045-04 (it records who returned the cash; D5 decides the closing). D5 blocks FIN-045-05; D13 blocks the occupancy part of FIN-045-06; no open product decision blocks FIN-045-01, whose completion still waits for FIN-044 to be done.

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
- L15 (Diego, choices, 2026-12-26): D9 = «El mismo que en la Web (recomendado)»; D8 = «Hasta la hora de salida, como en la Web (recomendado)»; D12 = «Vendedores de esa agencia y admin (recomendado)»; D6/D7 = «Que sirva para A4 y rollo térmico (recomendado)». Option texts in S18-S21.
- L16 (2026-12-26): PR #250 (FIN-045-01) merged as e0445f1 and deployed; the API answered on Railway. FIN-045-02 starts on `feat/fin-045-02-venta-mostrador` while FIN-045-01 still waits for FIN-044, so FIN-045-02 cannot be done before it.
- L17 (2026-12-26, T3, committed as d6f4358): counter sales reuse the web tables (`intento_compra.canal`, nullable `usuario_id` only for `Mostrador`) plus `venta_mostrador`; `POST`/`GET /api/mostrador/ventas`. RED: `tests/CounterSales` `--migrate` 8/11, `--run` 1/85. GREEN on disposable MySQL 26.7: `--migrate` 12/12, `--run` 85/85, CounterAuthorization 8/8 and 94/94, MySqlPurchase 594, MySqlAbonos 126, MySqlAdministration 126, MySqlTicketValidation 32, MySqlVehicles 173. 35 web requests identical against e0445f1. `MySqlPersistence --mysql` not run (needs a private fixture file).
- L18 (2026-12-26, T4): independent verification passed with findings (the verified code is included in d6f4358 together with the fixes made after it): all specs and the ten criteria PASS; 200 last-seat rounds plus two-departure and burst races without a double seat or a 5xx; 5 real deadlocks answered 409; the migration over data seeded at e0445f1 left 4,980 rows unchanged; `Down` refuses when there are counter sales; the real Railway database is unverified. Fixed after it: a service edited or deleted while a sale waited answered 500 (now `409 ventaConcurrente`); a departure falling while the sale was being quoted answered 400 (now `409 servicioYaSalio`); `tests/CounterSales --run` could not follow `--migrate` on the same database. Added regression tests for the expired lock wait and the departure during a lock wait, proven by temporary mutation. GREEN on disposable MySQL 26.7: `--migrate` 12/12, `--run` 89/89. Known consequence of S20: a seller who changes agency can no longer read or reprint their earlier sales.
- L19 (2026-12-26, planning): FIN-045-03 now depends on FIN-048-01 and gains the criterion that the seller is told no seats remain and the passenger travels standing before charging, with «Va parado» on the printed ticket (`odd/tasks/fin-048-lugares-parados.md`).
- L20 (2026-12-28, T5, commit a222c4f, branch `feat/fin-045-03-pantalla-venta` from fa60420): `/mostrador` sells cash tickets and reprints by sale number; the administrator only reprints. API contract unchanged. Standing: «si no hay acientos disponibles, el vendedor le dice, que no hay asientos disponibles q le toca ir parado.» Acceptance covers the whole sale, so with it the Web sends `numeroAsiento` on every seated numbered leg; a leg without it could turn standing unannounced. `tests/WebCounter` 108/108 (RED 9/85 before the code); WebPurchase 429/429, WebAuthentication 419/419, other Web* and AuthenticationContracts 98/98 pass; Web build 0 warnings. Walkthrough in headless Edge with local API, disposable MySQL and a TCP forwarder that dropped one response: one sale after retry, price change, seat and last-seat lost, 80 mm and A4 PDFs, QR decoded from the PDF validated once then «yaUtilizado». No physical printer or phone camera. Known limit: reloading the tab loses the pending key (session and storage are memory only) and the API has no lookup by `claveVenta`.
- L21 (2026-12-30, T5): independent verification of 961c41e: FAIL with two blockers, no duplicate sale. (B1) after a lost response a retry answered `409 ventaConcurrente` said «No se vendió…» while the first request could still commit (reproduced). (B2) the leave-page prompt existed only on the counter form, not on other pages nor after a 401. Fixes, not committed: after a lost response only the API's sale rejections (400, 404, `importeCambiado`, `requiereViajarParado`, `asientoNoDisponible`, `servicioYaSalio`, `claveReutilizada`) discard the key, anything else stays unknown; one `NavigationLock` in `MainLayout`; ticket margins moved to a named `@page ticket`; how-to updated. RED `tests/WebCounter` 126/141, GREEN 141/141; WebPurchase 429/429, WebAuthentication 419/419, WebAbonos 43/43, WebAssistant 68/68, WebMap 14/14, WebMisCompras 32/32, WebVehicles 45/45; Web build 0 warnings. Headless Edge print-to-PDF of static pages with the real `app.css`: tickets at 80 mm and A4 keep 2 pages and 4 mm margins; a page without tickets recovers the browser margins. Independent recheck pending.
- L22 (2026-12-30, T5): independent recheck of 14a8152: PASS. B1: the same forced-lock reproduction ended in one sale (CO-178), one payment, one ticket. B2: the browser asked on the sale screen, on `/horarios`, after a 401, signed out and with another account, and stopped on resolution; done with ego-browser, the native dialog confirmed in headless Edge because ego-browser suppresses it. Unverified: the native dialog after a 401 or with another account, the two-ticket PDF from the live page with the new CSS, a physical printer, a phone camera and Railway. Diego chose «Corregirlo en este PR (recomendado)»: «Al volver al mostrador ve el motivo y «No se vendió nada». Es un cambio chico con su prueba.» Fix (this commit): a sale rejected while the seller is on another page is kept in memory for that account and shown once on return, also when the seller is back before the answer; the closed form calls nothing. RED `tests/WebCounter` 149/157, GREEN 158/158; WebPurchase 429/429, WebAuthentication 419/419; Web build 0 warnings. This fix has no independent verification.
