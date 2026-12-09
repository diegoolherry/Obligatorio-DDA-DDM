# FIN-029 — Public map of in-progress trips on the Blazor home page

Backlog: `docs/tasks.json`, FIN-029. Branch `feature/fin-029-mapa-inicio`.
Anonymous API endpoint with the latest recent position of each in-progress service, and a map on `/` that refreshes it.

## Specs

- S1: "La pantalla de inicio muestra, sin ingresar, un mapa con un marcador por cada servicio en curso con posición reciente, identificado por su servicio y su ruta."
- S2: "Los servicios sin posición o con posición desactualizada no muestran marcador."
- S3: "El endpoint público no expone la identidad del cobrador ni datos de pasajeros o compras; una prueba automatizada lo verifica."
- S4: "El mapa se actualiza periódicamente y los marcadores se mueven con las nuevas posiciones."
- S5: "La Web compila y el recorrido manual del camino feliz queda descrito en el PR."

## Tasks

- T1 (S1-S3) inline: API `GET api/mapa/viajes` (anonymous), service + repository bulk query, tests in `tests/Geolocation`. Commit: pending.
- T2 (S1, S2, S4, S5) inline: Web client, multi-marker map component, home page with periodic refresh, docs. Commit: pending.
- T3 (S1-S5) verify: independent verification (Risk item 2: new anonymous endpoint). Commit: n/a.

## Log

- L1 (user, 2026-12-08): «toca implementar el mapa de inicio, q esta en task» / «list ya estan en main»
- L2 (parent): "en curso" = scheduled window `Salida <= ahora (hora de Uruguay) <= Llegada`; "reciente" = age <= `Ubicacion:UmbralDesactualizacionSegundos` (same threshold as the passenger page). A bus running late past its scheduled `Llegada` disappears from the map; assumption to confirm with the team in the PR.
- L3 (parent): route label = `RutaCatalogo.Nombre` via `Servicio.SalidaCatalogoId → SalidaCatalogo.RutaId`; services without catalog link fall back to "Origen → Destino".
