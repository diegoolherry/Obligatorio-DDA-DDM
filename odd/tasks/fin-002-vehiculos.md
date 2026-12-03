# FIN-002: configuraciones académicas de vehículos y asientos por salida

Owner Diego, reviewer Enzo. Branch `feature/fin-002-vehiculos` from `main` (ca18a43), own PR. Reuses the unpublished FIN-002 commits from `feature/fin-017-vehiculos` (1447f86, 925565f model part); migrations are regenerated on top of main. FIN-017 waits and is rebased after this merges.
High-risk: migration (item 1) → independent verification.

## Specs

- **S1 Planos 2+2.** Backlog criterion: «Pruebas verifican 2+2, pasillo central y numeración por fila: 22/42/46 terminan en dos asientos izquierdos; 28 contiene siete filas completas.» `docs/reference/final-scope.md`: «Configuraciones aprobadas para esta propuesta: **22, 28, 42 y 46 asientos**, con **2+2 y pasillo central**, numeración por fila de izquierda a derecha, avanzando desde el frente. Son planos académicos, no planos oficiales verificados.»
- **S2 Vehículo determina la salida.** Backlog criterion: «El vehículo asignado determina configuración y asientos de salida; salidas distintas del mismo vehículo tienen inventarios independientes.»
- **S3 Sin plano inventado.** Backlog criterion: «Configuración ausente o incompatible no ofrece un plano inventado; cambios de vehículo fuerzan revalidación y la política de reasignación se acuerda antes de implementarla.»
- **S4 Política de reasignación (acordada).** Diego, 2026-12-03, eligió «Permitir solo si entran todos (recomendado)»: «El cambio se acepta si cada asiento vendido o retenido existe en el plano nuevo; si no, se rechaza con 409. Los números se conservan porque la numeración por fila es la misma.»
- **S5 Mapa ruta→vehículo.** Approved in FIN-017 S4 («Sí, esta propuesta»): Nueva Palmira–Colonia and Polancos variants 46; Carmelo–Mercedes 42; short routes (Ombúes/Conchillas–Radial, Carmelo–Nueva Palmira, Nueva Palmira–Agraciada) 28; demo Radial→Colonia 46.
- **S6 Sin afirmar flota real.** Backlog description: «sin afirmar planos oficiales ni asignaciones de línea regular.»

## Tasks

| ID | Specs | Route | Commit |
|---|---|---|---|
| T1 Backlog FIN-002 in_progress, feature doc, final-scope policy | S4 | inline | |
| T2 Port layouts, Vehiculo, route map, InventarioSalida + tests/VehicleLayouts | S1, S3, S5, S6 | inline | |
| T3 Vehiculo table, vehiculo_id on ruta/salida, demo salidas use their vehicle; migration + SQL regenerated on main | S2, S5 | inline, verify (item 1) | |
| T4 Vehicle reassignment of a salida with revalidation (API + tests) | S3, S4 | inline | |
| T5 Web: show vehicle/plan of a salida and change it (admin) | S2, S4 | inline | |
| T6 Docs (api.md, data-model, final-scope), manual walkthrough | S1-S6 | inline | |

## Log

- **L1** (2026-12-03, Diego): «arrancamos con FIN-002 de @docs/tasks.json , antes deberias de hacer git pull en main»
- **L2** (2026-12-03, Diego): reassignment policy «Permitir solo si entran todos (recomendado)»; on prior work asked «y que pasa con FIN-017?», then chose «PR propio reusando los commits (recomendado)».
- **L3** `git pull` on main: already up to date at ca18a43.
