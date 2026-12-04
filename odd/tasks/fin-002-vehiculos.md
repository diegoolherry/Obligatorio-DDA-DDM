# FIN-002: configuraciones académicas de vehículos y asientos por salida

Owner Diego, reviewer Enzo. Branch `feature/fin-002-vehiculos` from `main` (ca18a43), own PR. Reuses the unpublished FIN-002 commits from `feature/fin-017-vehiculos` (1447f86, 925565f model part); migrations are regenerated on top of main. FIN-017 waits and is rebased after this merges.
High-risk: migration (item 1) → independent verification.

## Specs

- **S1 Planos 2+2.** Backlog criterion: «Pruebas verifican 2+2, pasillo central y numeración por fila: 22/42/46 terminan en dos asientos izquierdos; 28 contiene siete filas completas.» `docs/reference/final-scope.md`: «Configuraciones aprobadas para esta propuesta: **22, 28, 42 y 46 asientos**, con **2+2 y pasillo central**, numeración por fila de izquierda a derecha, avanzando desde el frente. Son planos académicos, no planos oficiales verificados.»
- **S2 Vehículo determina la salida.** Backlog criterion: «El vehículo asignado determina configuración y asientos de salida; salidas distintas del mismo vehículo tienen inventarios independientes.»
- **S3 Sin plano inventado.** Backlog criterion: «Configuración ausente o incompatible no ofrece un plano inventado; cambios de vehículo fuerzan revalidación y la política de reasignación se acuerda antes de implementarla.»
- **S4 Política de reasignación (acordada).** Diego, 2026-12-03, eligió «Permitir solo si entran todos (recomendado)»: «El cambio se acepta si cada asiento vendido o retenido existe en el plano nuevo; si no, se rechaza con 409. Los números se conservan porque la numeración por fila es la misma.»
- **S5 Mapa ruta→vehículo.** Approved in FIN-017 S4 («Sí, esta propuesta»): Nueva Palmira–Colonia and Polancos variants 46; Carmelo–Mercedes 42; short routes (Ombúes/Conchillas–Radial, Carmelo–Nueva Palmira, Nueva Palmira–Agraciada) 28; demo Radial→Colonia 46.
- **S7 Retenciones vencidas.** Diego, 2026-12-03, eligió «Bloquear el cambio (recomendado)»: «Ese asiento cuenta como «usado» y se devuelve 409, así no se borra historial.» Any `hold_asiento` row of the salida (active or expired) and every sold ticket seat counts as used.
- **S8 Web admin.** Diego, 2026-12-03, eligió «API + Web admin (recomendado)»: «En Administración operativa, junto a cada servicio, se ve el vehículo de la salida, con un selector para cambiarlo y el mensaje si se rechaza.» Context (Diego): «un usuario no puede cambiar el obmnibus, o eso seria para admin» → only the Administrador role.
- **S9 API contract (parent design, all under `[Authorize(Roles = "Administrador")]`, controller `Controllers/Operational/SalidasController.cs`, route `api/administracion/salidas`).**
  - `GET api/administracion/salidas/vehiculos` → 200 `VehiculoDto[]` `{ id, nombre, cantidadAsientos }` ordered by cantidadAsientos.
  - `GET api/administracion/salidas?fecha=yyyy-MM-dd` → 200 `SalidaVehiculoDto[]` `{ salidaId, fecha, vehiculoId (nullable), cantidadAsientos (nullable) }` for salidas of that date ordered by id; bad/missing fecha → 400 «La fecha debe tener el formato yyyy-MM-dd.».
  - `PUT api/administracion/salidas/{salidaId}/vehiculo` body `CambioVehiculoDto { vehiculoId }` (required) → 200 `SalidaVehiculoDto`; unknown salida → 404; unknown vehiculoId → 400 «El vehículo {id} no existe.»; `VehiculoIncompatibleException` → 409 with its message; `ConfiguracionAsientosException` → 409 with its message; `DbUpdateException` or `DbException` (lock wait timeout on the salida row, MySQL 1205) → 409 «No se pudo guardar porque otra operación está usando el mismo dato. Volvé a intentarlo.».
  - PUT runs in one `ReadCommitted` transaction that first locks the salida row with `SELECT fecha FROM salida WHERE salida_id = @salidaId FOR UPDATE` (same lock purchase and confirmation take), then reads used seats (sold: `OcupacionAsientosCompra.TicketsConfirmados(...)` where `SalidaId == salidaId && NumeroAsiento.HasValue`, no interval filter; held: every `HoldsAsiento` row with that `SalidaId`), calls `ReasignacionVehiculo.Planificar`, adds/removes `AsientoSalida` rows, sets `Salida.VehiculoId` and sets `Capacidad` of the salida's `Servicio` rows with `PoliticaAsiento.AsignacionAutomatica`, saves and commits. Same vehicle → no changes, 200.
- **S6 Sin afirmar flota real.** Backlog description: «sin afirmar planos oficiales ni asignaciones de línea regular.»

## Tasks

| ID | Specs | Route | Commit |
|---|---|---|---|
| T1 Backlog FIN-002 in_progress, feature doc, final-scope policy | S4 | inline | c2ab7f3 |
| T2 Port layouts, Vehiculo, route map, InventarioSalida + tests/VehicleLayouts | S1, S3, S5, S6 | inline | c182bd6 |
| T3 Vehiculo table, vehiculo_id on ruta/salida, demo salidas use their vehicle; migration + SQL regenerated on main | S2, S5 | inline, verify (item 1) | 39842f6, 64448ca |
| T4a Pure reassignment rule `ReasignacionVehiculo` + VehicleLayouts checks | S3, S4, S7 | inline | f3d5412 |
| T4 Vehicle reassignment endpoints (controller/service/repository, DI, tests) | S3, S4, S7, S9 | worker (context backstop), verify (item 4) | d4e86ce |
| T5 Web: vehicle of each salida + selector in Administración operativa | S8, S9 | worker (context backstop) | e0b4055 |
| T6 Docs (api.md, data-model, final-scope), manual walkthrough | S1-S6 | inline | 53bb595, a05189c; E2E L11 |
| T7 MySQL race test: vehicle reassignment vs seat purchase (`tests/MySqlVehicles`) | S4, S7, S9 | worker (context backstop) | b74bc18, 31ffaeb |

## Log

- **L1** (2026-12-03, Diego): «arrancamos con FIN-002 de @docs/tasks.json , antes deberias de hacer git pull en main»
- **L2** (2026-12-03, Diego): reassignment policy «Permitir solo si entran todos (recomendado)»; on prior work asked «y que pasa con FIN-017?», then chose «PR propio reusando los commits (recomendado)».
- **L3** `git pull` on main: already up to date at ca18a43.
- **L4** T3 independent verify (mx878gee-3-zqoe): migration generated, additive, SQL byte-identical, no pending model changes; S2 and S5 PASS. Defect: RouteCatalog stopped compiling (HorariosPublicados referenced EscenarioOperativoDemo) → fixed in 64448ca, RouteCatalog 201/201, VehicleLayouts 83/83. Pre-existing on main (not this branch): tests/OperationalAdministration does not compile (AbonosService/TicketsService need ParametrosUbicacion). Open reading to confirm: NP-CAR-P/CAR-NP-P Polancos variants get 28 as short routes.
- **L5** (2026-12-03, Diego): expired holds on a seat to remove → «Bloquear el cambio (recomendado)». Web scope question answered with «para pero un usuario no puede cambiar el obmnibus, o eso seria para admin, aca me perdi» (pending clarification).
- **L6** (2026-12-03, Diego): after the explanation that only the admin changes the vehicle, chose «API + Web admin (recomendado)». T4a RED observed (ReasignacionVehiculo missing), GREEN VehicleLayouts 89/89.
- **L7** T4 worker: endpoints, VehicleLayouts 110/110 (RED CS0246 first). T5 worker: «Vehículos por salida» table (ServicioDto has no SalidaId), WebVehicles 22/22. Parent found Web `SalidaId` typed `int` vs API string `SA-n` (S9 did not fix the type); RED with real ids, fixed to string + `Uri.EscapeDataString`, WebVehicles 22/22, Web build OK. T4 independent verify mx87ntey pending.
- **L8** T4 verify (mx87ntey-6-rzuq): S3, S4, S7 PASS; same salida lock as purchase/confirmation, no deadlock cycle (by reading; no MySQL). Defect: lock wait timeout on the raw `FOR UPDATE` surfaces as `DbException` → 500. Fixed: RED (VehicleLayouts unexpected EsperaBloqueoAgotada), controller maps `DbUpdateException or DbException` and `ConfiguracionAsientosException` to 409, GREEN 112/112; api.md corrected. Not run: MySQL race test (feasible in tests/MySqlPurchase, needs Diego's test DB).
- **L9** (2026-12-03, Diego): «vamos con el 1» → write the automated MySQL race test (AGENTS.md: concurrency invariants need automated tests). No `BERUTI_*` variable is set in the agent session; Diego runs the DB modes himself.
- **L10** (2026-12-03, Diego, local MySQL `berruticomprastests` / `berruti_purchase_test`): `--prepare` applied only VehiculosAsientos. First `--run`: lock-wait checks PASS (409 after 3,1 s); race «purchase first #1» FAILED with InvalidCastException at SalidasRepository.ReasignarVehiculoAsync:25 (materializing Salida.Fecha DateOnly; the provider returns DateTime). Fixed in 31ffaeb with an explicit DateOnly↔DateTime converter (RED metadata check in VehicleLayouts first; no model changes). Re-run reported by Diego: «MySQL vehicle reassignment checks passed. Test rows were intentionally retained.» (per-order win counts not pasted).
- **L11** E2E (2026-12-04, ego-browser, Diego: «hacelo vos»): MySQL267 restarted by Diego (the reset DROP had hit the known lock timeout); reset with the DPAPI demo password (27 salidas, 1242 seats = VE-46); API https 7053 + Web https 7054; admin login. Observed: empty state «No hay salidas con vehículo el …» on dates without data; 05/12 «Salida SA-1 · Vehículo académico de 46 asientos»; change to VE-28 → «Vehículo de la salida SA-1 cambiado a 28 asientos.» and the AsignacionAutomatica service shows «capacidad 28» while the Sin asiento one stays 30; back to VE-46 → «cambiado a 46 asientos.». Not exercised in the browser: the 409 for a sold/held seat outside the plan (needs a held seat > 22; covered by MySqlVehicles on real MySQL and WebVehicles for the message). Screenshots in .local/fin002-e2e/ (not versioned).
