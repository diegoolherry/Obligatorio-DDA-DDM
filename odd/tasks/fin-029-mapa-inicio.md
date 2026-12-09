# FIN-029 — Public map of in-progress trips on the Blazor home page

Backlog: `docs/tasks.json`, FIN-029. Branch `feature/fin-029-mapa-inicio`.
Anonymous API endpoint with the latest recent position of each in-progress service, and a map on `/` that refreshes it.

## Specs

- S1: "La pantalla de inicio muestra, sin ingresar, un mapa con un marcador por cada servicio en curso con posición reciente, identificado por su servicio y su ruta."
- S2: "Los servicios sin posición o con posición desactualizada no muestran marcador."
- S3: "El endpoint público no expone la identidad del cobrador ni datos de pasajeros o compras; una prueba automatizada lo verifica."
- S4: "El mapa muestra las posiciones vigentes al cargar la página y se actualiza al recargarla, sin refresco periódico (decisión de Diego, 2026-12-09: LeafletForBlazor acumula los marcadores al redibujar)."
- S5: "La Web compila y el recorrido manual del camino feliz queda descrito en el PR."

## Tasks

- T1 (S1-S3) inline: API `GET api/mapa/viajes` (anonymous), service + repository bulk query, tests in `tests/Geolocation` (52/52). Commit: 087624b.
- T2 (S1, S2, S4, S5) worker (context backstop): Web client, multi-marker map component, home page with periodic refresh, docs. Commit: pending.
- T4 (S1, S2, S4) worker: home map with OpenLayers.Blazor (L11-L12). Commit: d96da3b.
- T5 (S5) parent: PR #195 opened 2026-12-09; cross review by Enzo pending.
- T3 (S1-S5) verify: independent verification (Risk item 2: new anonymous endpoint); round 4 PASS S1-S5 on d96da3b (L14). Commit: n/a.

## Log

- L1 (user, 2026-12-08): «toca implementar el mapa de inicio, q esta en task» / «list ya estan en main»
- L2 (parent): "en curso" = scheduled window `Salida <= ahora (hora de Uruguay) <= Llegada`; "reciente" = age <= `Ubicacion:UmbralDesactualizacionSegundos` (same threshold as the passenger page). A bus running late past its scheduled `Llegada` disappears from the map; assumption to confirm with the team in the PR.
- L4 (parent, T2 design): LeafletForBlazor 4.2.0.6 facts from the DLL and `staticwebassets/Geometry/Leaflet/points.js`: `Map.Geometric.Points` has `Add(List<StreamPoint>)`, `Update(List<StreamPoint>, bool)`, `Remove()` (all) and `Remove(List<string> guids)`, `Appearance(Expression<Func<StreamPoint,bool>>)` with extensions `SetStyle(PointStyle)`, `SetPopup(Popup{title,content})`, `SetLabel(Label{title,text,xyAnchor,font})`. `PointStyle.title` only names the layer. `SetPopup` REPLACES the single popup expression (only the last call survives) and its content is literal, so per-point popups do not work. `SetLabel` expressions accumulate, and the label `text` is a template evaluated per point (`${value}` reads `StreamPoint.value`) and inserted as raw HTML (`<label>...${text}</label>`), so `value` MUST be HTML-encoded. Appearance expressions persist in the JS module and apply to points added later. Plan: points with `type = "viaje"` and `value = HtmlEncode(label)`; apply style + label once for `s => s.type == "viaje"`; on each refresh where the marker set changed, `Remove()` then `Add(...)` (same approach as `MapaPosicion`). Also a visible accessible list under the map identifies each trip (route, service, schedule, position age) so S1 does not depend only on Leaflet labels.
- L3 (parent): route label = `RutaCatalogo.Nombre` via `Servicio.SalidaCatalogoId → SalidaCatalogo.RutaId`; services without catalog link fall back to "Origen → Destino".
- L5 (verify, 2026-12-09, ego-browser E2E): S1-S3 PASS; S4 FAIL: old circles stayed after a refresh (2 → 4 `path.leaflet-interactive`) because `Remove()` does not clear circles in the titled layer; long labels overlapped (width measured from the `${value}` template). Fix: every redraw does Remove → Add → SetStyle → SetLabel (like `MapaPosicion`); map labels are short numbers matching the numbered list; error with «Reintentar» when there were no trips; loads serialized and cancellation caught on dispose.
- L6 (verify, 2026-12-09, E2E r2 on d77efe5): S4 still FAIL: circles 3 → 6 → 9 → 12 across refreshes and labels lost. Cause in LeafletForBlazor `points.js`: module-level `allItems` is never cleared and `_addPoints` redraws every entry, so each new `Guid.NewGuid()` marker stays forever (even on a new map component); `MapaPosicion` is safe because it reuses one fixed guid.
- L7 (user, 2026-12-09), choosing among Leaflet via IJSRuntime / fixed ids / no refresh: «Sin refresco: el mapa se actualiza solo al recargar». S4 rewritten in the backlog accordingly.
- L8 (verify, 2026-12-09, E2E r3 on 51e53d5): S2-S4 PASS; S1 FAIL: in-app navigation back to `/` (NavMenu «Inicio», no reload) keeps the circles but loses all labels; visiting `/pasajero/ubicacion` and back mixes layers both ways (home shows «Ómnibus» + 4 circles for 3 trips; passenger map lists «Viajes en curso»), a cross-regression with FIN-020. Same root class: LeafletForBlazor module-level JS state.
- L9 (user, 2026-12-09): offered (A) own Leaflet JS via IJSRuntime for the home map only or (B) forced full reload on map pages. User: «no entiedo como podemos seguir», then «continua» (parent started A), then «nono frena» and «no quiero ni la opcion a ni la opcion b». Option A was cancelled before any edit.
- L10 (user, 2026-12-09): «Pausar FIN-029 y decidirlo con Enzo». FIN-029 set to `blocked`; branch kept at 51e53d5 plus this log, no PR.
- L11 (research + spike, 2026-12-09): alternatives searched; OpenLayers.Blazor 2.6.0 (MIT, net8/9/10, per-map JS state keyed by map id, disposed with the component) passed a throwaway ego-browser spike next to LeafletForBlazor: 3 numbered markers, move without duplicates, A↔B in-app navigation without mixing, clean console. Coordinates are (lng, lat). ol.js 10.6.1 (BSD-2-Clause) is not in the package.
- L12 (user, 2026-12-09): «Sí, solo para el inicio»; ol.js from «Copia en wwwroot/lib/ol»; refresh: «Mantener sin refresco» (current S4). FIN-029 back to in_progress.
- L13 (user, 2026-12-09): asked why not LeafletForBlazor plus an «Actualizar» button; after the explanation: «okey entoces segui con OpneLayers y docuementa esta decicion tecnica en el project report». Decision recorded in docs/project-report.md §4 Decisiones.
- L14 (verify, 2026-12-09, E2E r4 on d96da3b, ego-browser): S1-S5 PASS. Geolocation 52/52, WebMap 14/14, WebAuthentication 217/217, Web/API builds 0/0. Home keeps exactly 3 numbered markers across in-app navigation (Inicio↔Horarios, Inicio↔/pasajero/ubicacion); the passenger map shows only «Ómnibus». Non-blocking: OpenLayers.Blazor logs «Error during Map disposal» on circuit teardown after a full reload (harmless); stale Leaflet comments in Home.razor fixed by the parent; ol.js.map not vendored (404 only with DevTools).
