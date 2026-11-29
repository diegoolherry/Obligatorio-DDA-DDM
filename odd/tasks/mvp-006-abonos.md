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
| T2 API: abono model/state, assign or renew a related pair, passenger query, collector validation with atomic one-unit discount, migration + SQL script, tests, docs/reference/api.md | S2–S6 | pending (item 4, item 1) | — |
| T3 Web (Blazor): admin assign/renew and passenger «Mis abonos» with QR | S2, S3, S6 | pending | — |
| T4 Mobile: passenger «Mis abonos» with QR; collector validates abonos in «Validar» | S3–S6 | pending | — |

## Log

- L1 (Diego, 2026-11-29): «listo, mergeado. Puedo seguir yo con MVP-006.» → elegido: «Sí, ya lo hablé con Enzo; arrancá por los mockups».
- L2 Exploration (gentle-ai-explore mx2cjsdi): next mockup is M28 (`design/fin-010/scripts/m3.js` pattern, `run.sh n2 <script>`, `design:refine` per root, `export-frames`); Web mockups live in `design/fin-010-03/berrutti-web.op`. No abono code exists in src/. Docs define states Activo/Agotado/Vencido/Suspendido (`mvp.md:233-239`), one QR per abono, both directions per stop pair (RN-13), `0 <= saldo <= iniciales`. Open in docs: renewal, vigencia format, collector flow, suspension, which route the admin picks.
- L3 (Diego, 2026-11-29) decisions: renovar → «Par nuevo q remplaza el anterior, ademas de que tiene que poder haber abonos para cada ruta.»; vigencia → «Mes calendario»; cobrador → «Mismo escáner, la API distingue (recomendado)»; suspender → «Sí, suspender y reactivar (recomendado)».
- L4 (Diego, 2026-11-29) on «cada ruta»: «Origen y destino; un abono por tramo del itinerario» — any stop pair of the catalog; one abono per tramo (two with one transfer, one if direct). The backlog AC (S2) still holds for the transfer itinerary; S2 is extended below, not replaced.
- L5 (Diego, 2026-11-29) on mockup open questions (fin-010-03 README 9, 10, 11, 14): suspensión → «El conjunto entero (recomendado)»; renovación → saldo sobrante «Se pierde (recomendado)»; duplicados → «Sí, si son itinerarios distintos (recomendado)» (same itinerary in the same month is rejected; use Renovar); QR inactivo → «No, se oculta con el motivo (recomendado)». W10/W14 showed per-abono suspension and must be updated to suspend the whole set.
