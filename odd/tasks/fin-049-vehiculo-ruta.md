# FIN-049 — Route vehicle: keep on edit and assign from administration

Backlog task FIN-049 (`docs/tasks.json`), branch `fix/fin-049-vehiculo-ruta`.

## Specs

- S1 Request, «A. Vehículo de la ruta (recomendado)»: «No perder el vehículo al editar y poder asignarlo desde la administración». Presented as: «Al editar una ruta se borra su vehículo, y después falla la generación de servicios. Tampoco se puede asignar uno desde la administración.»
- S2 Editing a route without mentioning a vehicle, or deactivating it, keeps its current vehicle.
- S3 The route write contract takes an optional `vehiculoId` (absent or null preserves on update; accepted on create). Unknown id: `400` «El vehículo {id} no existe.», nothing stored. The read DTO exposes it.
- S4 The Web route form picks the vehicle, preselects it when editing, requires it when creating, and the list shows it or that none is assigned. A vehicle list load failure does not lose the route's vehicle.
- S5 A route created or edited this way goes through service generation. Changing the vehicle never changes already generated departures.

## Tasks

- [x] API: preserve, assign, validate and expose the route vehicle (S2, S3).
- [x] Generation: services added to an existing departure take that departure's capacity (S5).
- [x] Web: select, list text and load failure (S4).
- [x] Tests and docs.
- [x] Independent verification: PASS with advisories.
- [x] Fix the vehicle select shown by the browser E2E (S4).
- [x] Browser rerun on the corrected code.
- [ ] Diego's approval.

## Log

- 2026-12-30: findings 1 and 2 of the catalog feature docs fixed. Vehicle ids are compared exactly, because generation looks them up by that text and MySQL ignores case. No migration: `ruta.vehiculo_id` already exists. RED observed in `tests/RouteCatalog` and `tests/WebVehicles` before each change.
- Browser E2E (Chromium, reproduced twice): from the create form, «Editar» on a route without vehicle showed the 22-seat model while the form stayed empty, so saving stored no vehicle. Cause: the chosen empty `<option>` was replaced and Blazor did not resend the unchanged value. Fix: one stable empty option and a new select per edited route (`@key`). The render-tree harness cannot see the browser's selection, so the regression check asserts the select's component identity across transitions (observed RED); the browser rerun is pending.
- Independent verification: PASS, no blockers, with advisories. Corrections: the locked-stops notice now mentions the vehicle, a check covers a service added to a departure reassigned to another vehicle (fails with the previous capacity line), and a line reference in the feature docs was updated.
- Known pre-existing narrow race, not addressed: generation reads the departure's vehicle without a lock, so a simultaneous vehicle change can leave a new service with the previous capacity.
- 2026-12-30: commit 47e8813, PR #256 open. Browser rerun (ego-browser, Chromium; disposable API, Web and MySQL) PASSED on the corrected code: «Sin vehículo asignado» shows in every create/edit/cancel transition; saving without choosing leaves the route without vehicle; repair, create, vehicle change and deactivation (vehicle kept in the database) work; a route created in the Web generated 2 services of 42 seats (its catalog departure and the generation were requested through the API). The select fix came after the independent verification. Only Diego's approval is pending.
