# MVP-006: asignación, consulta y consumo de abonos

Owner Diego, reviewer Enzo (reassigned from Enzo by team agreement, 2026-11-29). Chained branches `feature/mvp-006-01-mockups` (from `origin/main` a14e592), then API, Web and Mobile slices.
High-risk units for later slices: atomic one-unit discount without negative balance (item 4, concurrency) and the abono schema migration (item 1).

## Specs

- S1 (backlog evidence): "Antes de implementar, diseñar los mockups de sus pantallas (Mis abonos) en OpenPencil con el sistema de diseño de FIN-010 (design/fin-010, decisión de Diego del 2026-11-16)."
- S2 (AC): "Una asignación de 20 unidades crea dos abonos relacionados con la misma cantidad inicial y saldos independientes."
- S3 (AC): "El pasajero puede consultar vigencia, saldo y QR de cada abono desde Blazor y React Native."
- S4 (AC): "Una validación válida descuenta exactamente una unidad solo del abono del tramo actual."
- S5 (AC): "Los abonos sin saldo, vencidos o suspendidos son rechazados sin permitir saldo negativo."
- S2b (L3, L4): the admin picks origin, destination, calendar month and units; the API creates one abono per tramo of that itinerary, all with the same initial units and independent balances. Renewing creates a new set that replaces the previous one. The admin can suspend and reactivate. The collector uses the same «Validar» scanner; the API tells ticket from abono by the opaque QR.
- S6 (description): "Implementar el flujo completo de abonos: el administrador asigna o renueva dos abonos relacionados para un itinerario; el pasajero los consulta y muestra su QR; el cobrador los valida y la API descuenta una unidad del abono del tramo correspondiente de forma atómica."

## Tasks

| ID | Specs | Route | Commit |
|---|---|---|---|
| T1 Mockups in `design/fin-010`: passenger «Mis abonos» (Mobile and Blazor), abono QR detail, admin assign/renew, collector abono results (válido with remaining balance, sin saldo, vencido, suspendido) + README | S1, S3, S5, S6 | two parallel gentle-ai-worker: Mobile M28–M40 (`scripts/m4.js`, refine 13/13 no fixes, lint no contrast issues; saldo bar width fixed 295→311, M28 rechecked), Web W10–W16 in `design/fin-010-03` (refine 7/7, lint 28 style warnings, no contrast); parent viewed M28, M38, W11. Open questions: fin-010 README 7, fin-010-03 README 9–14. Slice boundary: mockups PR ends here (.op files are generated, large diff) | e8dc49a, 9816666 |
| T2a API: abono set + abono model and states, migration + generated SQL script, admin itinerary options (origin/destination → candidate itineraries with tramos), assign, renew (replaces, leftover lost), suspend/reactivate the whole set, admin list, passenger query (QR only for Activo), tests, docs/reference/api.md | S2, S2b, S3, S6 | pending (item 1 migration) | — |
| T2b API: collector validation of abono QRs in the existing ticket validation endpoint (API tells ticket from abono), atomic one-unit discount on the current tramo only, rejections sin saldo/agotado, vencido, suspendido, otro tramo without changes, never negative, concurrency tests (in-process + MySQL harness like MySqlTicketValidation) | S4, S5, S6 | pending (item 4 concurrency) | — |
| T3 Web (Blazor): admin assign/renew and passenger «Mis abonos» with QR | S2, S3, S6 | pending | — |
| T4 Mobile: passenger «Mis abonos» with QR; collector validates abonos in «Validar» | S3–S6 | pending | — |

## Log

- L1 (Diego, 2026-11-29): «listo, mergeado. Puedo seguir yo con MVP-006.» → elegido: «Sí, ya lo hablé con Enzo; arrancá por los mockups».
- L2 Exploration (gentle-ai-explore mx2cjsdi): next mockup is M28 (`design/fin-010/scripts/m3.js` pattern, `run.sh n2 <script>`, `design:refine` per root, `export-frames`); Web mockups live in `design/fin-010-03/berrutti-web.op`. No abono code exists in src/. Docs define states Activo/Agotado/Vencido/Suspendido (`mvp.md:233-239`), one QR per abono, both directions per stop pair (RN-13), `0 <= saldo <= iniciales`. Open in docs: renewal, vigencia format, collector flow, suspension, which route the admin picks.
- L3 (Diego, 2026-11-29) decisions: renovar → «Par nuevo q remplaza el anterior, ademas de que tiene que poder haber abonos para cada ruta.»; vigencia → «Mes calendario»; cobrador → «Mismo escáner, la API distingue (recomendado)»; suspender → «Sí, suspender y reactivar (recomendado)».
- L4 (Diego, 2026-11-29) on «cada ruta»: «Origen y destino; un abono por tramo del itinerario» — any stop pair of the catalog; one abono per tramo (two with one transfer, one if direct). The backlog AC (S2) still holds for the transfer itinerary; S2 is extended below, not replaced.
- L5 (Diego, 2026-11-29) on mockup open questions (fin-010-03 README 9, 10, 11, 14): suspensión → «El conjunto entero (recomendado)»; renovación → saldo sobrante «Se pierde (recomendado)»; duplicados → «Sí, si son itinerarios distintos (recomendado)» (same itinerary in the same month is rejected; use Renovar); QR inactivo → «No, se oculta con el motivo (recomendado)». W10/W14 showed per-abono suspension and must be updated to suspend the whole set.
- L6 (Diego, 2026-11-29) remaining API rules: months → «El mes en curso o uno futuro (recomendado)» (past month rejected; current month still covers day 1 to last day); units → «Entre 1 y 60 (recomendado)» (integer 1..60 per abono); several itineraries between origin and destination → «El admin elige el itinerario (recomendado)» (form lists options with their tramos; no itinerary → warn and block confirm).
- L7 Slice boundary: T1 delivered as PR #143 (feature/mvp-006-01-mockups). T2 split into T2a (assignment lifecycle) and T2b (atomic validation) on chained branch feature/mvp-006-02-api.
- L8 Verify mx2edgdb (T2a): migration OK (script matches EF output, only new tables, Down order OK), auth OK, suites green; tests/OperationalAdministration already failed to compile on origin/main (TicketsService needs ParametrosUbicacion). Findings: F1 renew fixed to same month vs W13; F2 real repository untested on MySQL; F3 options from next 14 days only; F4 renewing a suspended set reactivates it, suspension write ignores affected rows; F5 60 cap not a DB CHECK; F6 reverse direction counted as another itinerary; F7 seed month uses machine time, renew 201 without Location. T2a was implemented before its tests (RED by 12 mutations, 11 caught).
- L9 (Diego, 2026-11-29): renew month → «Sí, elige el mes como en W13 (recomendado)» (same itinerary, current or future month, new units; current set stops being used; reject if that itinerary already has a set in the chosen month); renewing a suspended set → «Se rechaza: primero hay que reactivar (recomendado)»; reverse direction → «Sí, es el mismo itinerario (recomendado)»; itinerary options → «Usar los servicios del mes elegido (recomendado)».
- L10 T2a corrections (worker mx2exibg, test-first: RED 150/184, GREEN 202/202; TicketValidation 73/73, RouteCatalog 201/201, PurchaseHolds 83/83, build 0/0). Worker could not run `ef migrations remove` (needs DB) and hand-edited the migration; parent regenerated it without DB (snapshot restored from origin/main, migration files deleted, `ef migrations add`): new id 20261129224210_AbonosAsignacion, Up() identical to the hand-edited one, script regenerated, has-pending-model-changes clean. Implementation decision: renewing a set whose month already ended into the current or a future month is allowed.
