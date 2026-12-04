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

- T1 [S2, S5] API: passenger purchases query (`GET` endpoint, own DTOs, owner from token) + automated authorization test. Route: inline. Risk: item 2 (owner authorization). Commit: —
- T2 [S1, S3] Web: "Mis compras" Blazor page, service, nav entry, QR per ticket, loading/empty/error/retry. Route: inline. Commit: —
- T3 [S4] Docs (`docs/reference/api.md`), API + Web build/tests, independent verify of T1, PR walkthrough text. Route: inline + `gentle-ai-verify`. Commit: —

## Log

- L1 (user, 2026-12-04): "termine de implementar FIN-017, estamos en una rama q no nos conviene, deberiamos empezar otra tarea, crear su rama y su worktree y hacerla" — user chose FIN-019.
- L2: FIN-019 set `in_progress`, startedAt 2026-12-04T15:07:12-03:00, assignee Diego, reviewer Enzo.
- L3 (Diego, 2026-12-04): asked how to handle «anulado» → chose «Sin 'anulado' por ahora»: show payment state and current ticket states (sinUsar/utilizado/vencido); full «anulado» left to FIN-013 and S3 recorded as partial.
- L4 (T1): RED = tests/PassengerPurchases did not compile (no GET /api/compras types). GREEN PassengerPurchases 25/25, TicketValidation 73/73 (unchanged), API build 0 warnings 0 errors. Shared code touched: TicketsService.Mapear and TicketsRepository.BuscarUsuarioActivoConRolAsync made internal static (visibility/parameter only).
