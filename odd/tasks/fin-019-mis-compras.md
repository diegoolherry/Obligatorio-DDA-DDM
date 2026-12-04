# FIN-019 — Mis compras y tickets QR del pasajero en Blazor

Branch `feature/fin-019-mis-compras` (worktree `.worktrees/fin019`, base `origin/main` 4f73de9).
Backlog authority: `docs/tasks.json` FIN-019. Assignee Diego, reviewer Enzo.

## Specs

- S1 — "El pasajero autenticado ve en Blazor la lista de sus compras con fecha, itinerario, importe y estado del pago, y en cada una los tickets emitidos con tramo, asiento si aplica, estado y su QR."
- S2 — "Un pasajero solo ve sus propias compras: la API rechaza la consulta de compras ajenas y sin sesión responde 401; una prueba automatizada cubre esa autorización."
- S3 — "La página modela carga, vacío, error y reintento; un ticket validado o anulado se muestra con su estado y sin presentarlo como vigente."
- S4 — "Las pruebas de la API pasan y el recorrido manual del camino feliz (comprar, ver la compra y mostrar el QR) queda descrito en el PR."
- S5 — Description: "Si la API no expone todavía la consulta de compras del pasajero, se agrega con DTO propios y autorización por dueño."

## Tasks

- T1 [S2, S5] API: passenger purchases query (`GET` endpoint, own DTOs, owner from token) + automated authorization test. Route: inline. Risk: item 2 (owner authorization). Verify mx9jhmx6 PASS S2/S5 (PassengerPurchases 25/25, TicketValidation 73/73, AbonoValidation 128/128, build 0/0; low: owner filter not run against real MySQL). Commit: ec1e259
- T2 [S1, S3] Web: "Mis compras" Blazor page, service, nav entry, QR per ticket, loading/empty/error/retry. Route: inline + worker (tests). Commit: f75485f
- T3 [S4] Docs (`docs/reference/api.md`), API + Web build/tests, independent verify of T1, PR walkthrough text. Route: inline + `gentle-ai-verify` + E2E worker. Commit: 9ca092e, 080121f, this log

## PR draft (español)

**Título:** FIN-019: Mis compras y tickets QR del pasajero en Blazor

**Resumen**
- API: `GET /api/compras` (rol `Pasajero`), dueño tomado del `sub` del token; compras confirmadas con fecha, itinerario, importe, estado del pago y tickets (tramo, asiento, estado, QR).
- Web: página `/pasajero/compras` («Mis compras» en el menú del pasajero) con carga, vacío, error y reintento; QR solo para tickets sin usar.

**Fuera de alcance:** no existe estado «anulado» de ticket; se informa el estado del pago (`devolucionPendiente`/`devuelto`). La invalidación queda para FIN-013.

**Verificación automatizada**
- `dotnet run --project tests/PassengerPurchases/PassengerPurchases.csproj` → 25/25 (401/403, aislamiento entre pasajeros, contrato JSON, SQL).
- `dotnet run --project tests/WebMisCompras/WebMisCompras.csproj` → 25/25.
- Sin regresiones: TicketValidation 73/73, AbonoValidation 128/128, WebAbonos 36/36, WebPurchase 213/213; builds API y Web sin advertencias.
- No se ejecutó contra MySQL real.

**Recorrido manual del camino feliz (ejecutado el 2026-12-04 con ego-browser: pasos 1–5 OK, error y reintento OK; requiere la base con las migraciones de `main`)**
1. Levantar API y Web; ingresar como pasajero.
2. Buscar un viaje en «Buscar viaje», comprar y aprobar el pago en Mercado Pago TEST.
3. Abrir «Mis compras»: la compra aparece arriba con fecha, itinerario, importe y «Pagada».
4. En un ticket «Sin usar», tocar «Mostrar QR de este ticket» y escanearlo con la app del cobrador: resultado válido.
5. Tocar «Actualizar»: el ticket pasa a «Validado» y ya no muestra QR.
6. Ingresar con otro pasajero: no ve esa compra.

Refs FIN-019

## Log

- L1 (user, 2026-12-04): "termine de implementar FIN-017, estamos en una rama q no nos conviene, deberiamos empezar otra tarea, crear su rama y su worktree y hacerla" — user chose FIN-019.
- L2: FIN-019 set `in_progress`, startedAt 2026-12-04T15:07:12-03:00, assignee Diego, reviewer Enzo.
- L3 (Diego, 2026-12-04): asked how to handle «anulado» → chose «Sin 'anulado' por ahora»: show payment state and current ticket states (sinUsar/utilizado/vencido); full «anulado» left to FIN-013 and S3 recorded as partial.
- L4 (T1): RED = tests/PassengerPurchases did not compile (no GET /api/compras types). GREEN PassengerPurchases 25/25, TicketValidation 73/73 (unchanged), API build 0 warnings 0 errors. Shared code touched: TicketsService.Mapear and TicketsRepository.BuscarUsuarioActivoConRolAsync made internal static (visibility/parameter only).
- L5 (T2): Web page /pasajero/compras, MisComprasCliente, DTOs, nav link; Web build 0 warnings 0 errors. QR only for sinUsar tickets; non-approved payment shows a warning. Web client tests delegated (mx9jk05n).
- L6 (T2): worker mx9jk05n added tests/WebMisCompras 25/25 (client contract, failures, malformed/unknown enum → ErrorFormato, state texts); re-run inline 25/25, WebAbonos 36/36, WebPurchase 213/213, Web build 0/0. Page rendering states (loading/empty/error/retry) covered only by manual walkthrough.
- L7 (T3): PR draft written above; slices ec1e259 (API, ~520 lines) and f75485f (Web, ~400 lines) can go as one PR or two chained PRs. Manual walkthrough NOT executed yet.
- L8 (E2E, ego-browser, 2026-12-04, worktree API+Web, local DB): first purchase attempts returned 500 because the local DB lacked migration 20261204124624_IntentoClaveCreacion (base commit b611e27, not FIN-019); Diego ran `scripts/update-local-db.ps1 -Apply` and restarted the API. Then: buy Ombúes → Colonia 07/12 (2 tramos, $350) with Mercado Pago TEST guest card → CO-1 confirmed; Mis compras shows date, itinerary, amount, «Pagada», both tickets «Sin usar» with QR; collector validation of TI-1 → `valido`; after «Actualizar» TI-1 shows «Validado» without QR (screenshot spot-checked by parent). curl GET /api/compras: 401 no token, 403 collector, 200 passenger. Pending: error/retry with the API stopped; second passenger isolation only covered by automated tests. Evidence: .local/fin019-e2e/ (not versioned). Observation outside scope: IntentosCompraController.Crear swallows exceptions without logging.
- L9 (E2E step 6): API stopped by Diego → «Actualizar» shows «No pudimos actualizar la lista – No se pudo contactar con la API…» with «Reintentar» while the purchase stays visible; API restarted → «Reintentar» recovers (Consultado 19:41 → 19:47). E2E complete except second-passenger isolation in the browser (single demo passenger; covered by automated tests).
