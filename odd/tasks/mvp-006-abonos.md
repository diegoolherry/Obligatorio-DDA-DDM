# MVP-006: asignación, consulta y consumo de abonos

Owner Diego, reviewer Enzo (reassigned from Enzo by team agreement, 2026-11-29). Chained branches `feature/mvp-006-01-mockups` (from `origin/main` a14e592), then API, Web and Mobile slices.
High-risk units for later slices: atomic one-unit discount without negative balance (item 4, concurrency) and the abono schema migration (item 1).

## Specs

- S1 (backlog evidence): "Antes de implementar, diseñar los mockups de sus pantallas (Mis abonos) en OpenPencil con el sistema de diseño de FIN-010 (design/fin-010, decisión de Diego del 2026-11-16)."
- S2 (AC): "Una asignación de 20 unidades crea dos abonos relacionados con la misma cantidad inicial y saldos independientes."
- S3 (AC): "El pasajero puede consultar vigencia, saldo y QR de cada abono desde Blazor y React Native."
- S4 (AC): "Una validación válida descuenta exactamente una unidad solo del abono del tramo actual."
- S5 (AC): "Los abonos sin saldo, vencidos o suspendidos son rechazados sin permitir saldo negativo."
- S6 (description): "Implementar el flujo completo de abonos: el administrador asigna o renueva dos abonos relacionados para un itinerario; el pasajero los consulta y muestra su QR; el cobrador los valida y la API descuenta una unidad del abono del tramo correspondiente de forma atómica."

## Tasks

| ID | Specs | Route | Commit |
|---|---|---|---|
| T1 Mockups in `design/fin-010`: passenger «Mis abonos» (Mobile and Blazor), abono QR detail, admin assign/renew, collector abono results (válido with remaining balance, sin saldo, vencido, suspendido) + README | S1, S3, S5, S6 | pending | — |
| T2 API: abono model/state, assign or renew a related pair, passenger query, collector validation with atomic one-unit discount, migration + SQL script, tests, docs/reference/api.md | S2–S6 | pending (item 4, item 1) | — |
| T3 Web (Blazor): admin assign/renew and passenger «Mis abonos» with QR | S2, S3, S6 | pending | — |
| T4 Mobile: passenger «Mis abonos» with QR; collector validates abonos in «Validar» | S3–S6 | pending | — |

## Log

- L1 (Diego, 2026-11-29): «listo, mergeado. Puedo seguir yo con MVP-006.» → elegido: «Sí, ya lo hablé con Enzo; arrancá por los mockups».
