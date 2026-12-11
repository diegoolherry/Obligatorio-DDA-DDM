# FIN-026 — Detalle del servicio en una pantalla aparte (Mobile)

Backlog: `docs/tasks.json`, FIN-026. Branch `feature/fin-026-detalle-servicio`, worktree `.worktrees/fin026`.
List → detail pattern for «Ubicación del servicio» (passenger) and «Compartir ubicación» (collector).

## Specs

- S1: "En «Ubicación del servicio» (pasajero), tocar un servicio abre una pantalla de detalle con la posición y el mapa (o su aviso cuando no está disponible) visibles sin desplazarse por la lista; «Volver» regresa a la lista conservando la posición."
- S2: "En «Compartir ubicación» (cobrador), tocar un servicio abre una pantalla de detalle con los pasos y el botón «Compartir»/«Detener» visibles sin desplazarse por la lista; la publicación en curso no se interrumpe al volver a la lista ni al cambiar de pestaña."
- S3: "Se conservan los estados de carga, vacío, error y reintento, los permisos de ubicación y las reglas existentes del marcador y la posición desactualizada; el recorrido se verifica manualmente en Expo Go y en el APK de prueba."

## Tasks

- T1 (S1-S3) worker: wire `ListWithDetail` / `ServiceDetailScreen` (already in `LocationParts.tsx`) into `ServiceLocation.tsx` and `LocationSharing.tsx`. Commit: 8a40bc7.
- T2 (S3) manual: Expo Go walkthrough (L6) and APK walkthrough (L7) done by Diego. Commit: n/a.

## Log

- L1 (user, 2026-12-08): «vamos con la tarea FIN-026, en su rama y su worktree»
- L2 (user, 2026-12-08): «si tenes q imlementar delega a el worker»
- L3 (parent): this branch adds `ListWithDetail` to `LocationParts.tsx` (list stays mounted so scroll position and loaded pages survive; see L5 for how it is hidden) and `ServiceDetailScreen` («Volver a la lista» at the top of a ScrollView). `ServiceChooser` options are now `button` role (hint «Abre el detalle del servicio», trailing «›»); while `disabled`, only the `selectedId` option stays tappable. `ServiceOptions` (ticket validation) stays `radio`.
- L4 (parent): `app/compartir.tsx` is not wrapped in `FocusedOnly`, so `LocationSharing` state (and sharing) survives tab changes; `app/ubicacion.tsx` is, so the passenger screen remounts on each visit. Android hardware back is not handled, consistent with `MyTickets`/`TicketDetail`.
- L5 (parent): verification finding 1: `display: 'none'` on the list wrapper may reset the scroll offset on Android, so S1 «conservando la posición» was not guaranteed. Fix: `ListWithDetail` keeps the list at `flex-1` (never hidden or resized) and draws the detail in an `absolute inset-0 bg-surface-50` overlay; the list gets `pointerEvents="none"`, `accessibilityElementsHidden` and `importantForAccessibility="no-hide-descendants"` while the detail is open.
- L6 (user, 2026-12-08, Expo Go on iPhone): passenger detail shows «Volver a la lista» on top, map without marker for a 30 min old position (stale notice) and with marker for a 34 s old one; «ya funciono el recorrido de cobrador tmb». Pending: APK walkthrough after PRs #189 and #187; Validar error on collector login is the bug fixed by PR #188, not FIN-026.
- L7 (user, 2026-12-08, APK EAS 3e5954d4 from main d886efa, Android): passenger «anda», collector «anda», Validar lists the services (PR #188), map shows «Mapa no disponible en esta versión.» without a crash. FIN-016 already done in main; FIN-026 closed in docs/tasks.json.
