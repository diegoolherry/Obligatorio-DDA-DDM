# FIN-013 — Anular tickets cuyo pago se devolvió
Branch `feature/fin-013-anular-tickets-devueltos`, worktree `.worktrees/fin013`. Backlog: `docs/tasks.json` FIN-013.
Path: ticket → compra_servicio.pago_id → pago.estado = 'Devuelto'. Tickets are never deleted.

## Specs
- S1 (validation): "Escanear el QR de un ticket cuya compra tiene el pago en estado Devuelto devuelve un resultado claro de ticket anulado por devolución y no consume el ticket." New `ResultadoValidacion.AnuladoPorDevolucion` (JSON `anuladoPorDevolucion`), with ticket data, `usadoUtc` null; the conditional UPDATE excludes refunded payments. Rejection priority: codigoInexistente → anuladoPorDevolucion → tramoIncorrecto → yaUtilizado → vencido.
- S2 (preservation): "Los tickets, la compra y el pago devuelto se conservan en la base; ningún flujo borra tickets."
- S3 (passenger): "El pasajero ve esos tickets como anulados y no puede mostrarlos como válidos." New `EstadoTicket.Anulado` (JSON `anulado`) wins over utilizado/vencido/sinUsar; listed under `anteriores`; Mobile and Web show "Anulado" and no QR.
- S4 (tests): "Una prueba automatizada cubre la validación de un ticket con pago Devuelto y la de un ticket con pago Aprobado."

## Tasks
- [x] T1 S1,S2,S4 — API: UPDATE + TicketRegistro.PagoDevuelto + result/state + tests (TicketValidation, MySqlTicketValidation) + docs/reference/api.md. Route: core inline (done, TicketValidation 86/86); T1b remainder (MySqlTicketValidation case, api.md, regression of AbonoValidation/PassengerPurchases) → gentle-ai-worker. Risk: item 3 (response enums consumed by clients), item 4 (concurrent UPDATE). Commit: 15ee72b
- [x] T2 S1,S3 — Mobile: contracts, parsers, format helpers (no QR when anulado), result `anuladoPorDevolucion` for the cobrador, MobileTickets/MobileTicketValidation tests. Route gentle-ai-worker. Commit: fbc704d
- [x] T3 S3 — Web: EstadoTicket.Anulado in MisCompras (no QR, text), WebMisCompras test. Route gentle-ai-worker. Commit: 8b1b644
- [ ] T4 — Independent verify (gentle-ai-verify, items 3 and 4), backlog evidence, PR. Commit: —

## Log
- L1 (user, 2026-12-07): "vamos con esta FIN-013 — Anular tickets cuyo pago se devolvió. Con su rama y worktree."
- L2 (decision, agent): anulado takes precedence over every other state because S3 says the passenger sees "esos tickets" as anulados; DevolucionPendiente does not void (backlog names only Devuelto).
- L3 (user, 2026-12-07): "la implemetacion delegala a un worker"
- L4 (evidence): TicketValidation 86/86, PassengerPurchases 26/26, AbonoValidation 128/128, WebMisCompras 30/30, Mobile node tests 59/59, mobile typecheck OK, API/Web build OK; MySqlTicketValidation --run not executed (no test DB). Independent verify launched (mxda8k56).
- L5 (evidence): gentle-ai-verify mxda8k56 verdict PASS for S1-S4 and risk items 3 and 4; no confirmed defects. Fixed stale test counts in docs/reference/api.md; MySqlAbonos builds. Backlog evidence updated; PR pending user approval.
