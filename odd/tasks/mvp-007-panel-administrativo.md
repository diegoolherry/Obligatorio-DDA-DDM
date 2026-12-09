# MVP-007 — Administrative panel and operational audit

## Objective and scope
Complete the API/Blazor administration panel, reusing existing abono and payment behavior.
Enzo implements; Diego reviews. Do not complete MVP-007 or change MVP-006 tracking/business rules.
The parent acceptance criteria in `docs/tasks.json` remain authoritative.

## Authorized start exception
Enzo authorized this start on 2026-12-04, when MVP-006 was in progress, against `main` at `4f73de9`.
MVP-006 is now done through PRs #143–#146; this historical exception did not change the dependency gate.
MVP-007 cannot become done until all dependencies are done and cross-review is confirmed.

## Delivery and constraints
- Strategy: stacked-to-main, one branch/PR per functional child, no tracker PR.
- Maximum 400 added + deleted lines per PR, including tests/docs; report generated files separately without hiding them.
- Initial total forecast: 800–1,100 authored lines before exact slicing; generated migration size is not yet known.
- First boundary: `4f73de982bed759b44ca53efbe83a10feb5d3a49`.
- No push, remote PR creation, or merge without authorization.
- Existing roles only, one role per user; retain the approved seven-day stateless JWT policy.
- Controller → Service → Repository → DbContext; typed DTOs, manual mapping, no new dependencies by default.
- Minimal shared instrumentation may add audit metadata, never alter assignment, renewal, consumption or validation rules.

## Functional work units
The first read-only user directory is independently useful and avoids shipping unaudited role mutations.
Later boundaries must be checked against actual diffs; do not split layers or omit tests to meet the limit.

- [ ] U1 / MVP-007-01: administrator user/role directory in API and Blazor, authorization tests, contract docs.
  Route: delegated direct; new API/Web logic and tests across multiple files.
  Branch: `feature/mvp-007-01-consulta-usuarios`; base: first boundary. Forecast: at most 400 total lines.
- [ ] U2 / MVP-007-02: assign an existing role with persistent actor/date audit; no dynamic roles/permissions.
  Route: delegated direct; mutation, atomic audit persistence and tests. Branch `feature/mvp-007-02-asignacion-roles`, base `945c2e18ab5dcfb158d0edbc3fb9be850930cde6`. Enzo explicitly requested this next slice on reviewed local U1; document its start exception while U1 delivery/review remains pending, never bypass completion dependencies.
- [ ] U3 / MVP-007-03: read-only administrative query of existing TEST payments with safe purchaser, amount, state and date fields.
  Branch: `feature/mvp-007-03-consultas-operativas`; base: `4c513761eb3c6e30e1a971fdf6062ad355861cc9`. Validation results are explicitly deferred to U5.
  Route: delegated direct; API/Web query behavior and focused tests.
- [ ] U4 / MVP-007-04: record actor/date audit events for existing administrative abono operations; history consultation is U6.
  Route: delegated direct; minimal explicit actor propagation and atomic persistence only, no MVP-006 rule changes. Branch `feature/mvp-007-04-auditoria-abonos`, base `ab86fc935581d38d111984055c5d3b864cd2b904`; start explicitly requested on reviewed local audit persistence, without bypassing completion dependencies.
- [ ] U5 / MVP-007-05: read-only query of previously recorded validation results, using only records with persisted `idValidacion`; show known actor/date without claiming full historical coverage.
  Route: delegated direct; branch `feature/mvp-007-05-consulta-validaciones`; base `5778b2d9bd86f000b77b88ed6db34d9dd4c54537`. Same explicitly documented user start exception for integrated MVP-006; no completion while it remains in progress.

- [ ] U6 / MVP-007-06: administrator API/Blazor consultation of role and abono audit history; no new event framework or schema.
  Route: delegated direct; branch feature/mvp-007-06-consulta-auditoria, base 18a6b58410de675a25ededb410c083be71e2ba36. User explicitly requested continuing audit work on local prior slices; start exception only, completion dependencies remain.

## Acceptance and verification
Each slice includes its behavior, tests and contract documentation. Run deterministic focused tests RED → GREEN where applicable.
Prove API authorization (401/403/admin), safe DTOs, and actor attribution for mutations; no actor supplied by the browser.
Run only affected builds/tests. Manual UI checks, real MySQL checks and Diego's cross-review remain explicitly pending until observed.
Do not run MVP-006's manual camera check. Preserve its task/document unchanged.

## Progress and next step
U1 is implemented as a read-only API/Blazor directory. U3 adds a read-only API/Blazor query of existing TEST payments; validation results are deferred to U5 / MVP-007-05. The MVP-007 parent and children remain in progress until delivery and cross-review are complete.

- Verification: writer focused checks 9/9; independent focused checks 9/9; AuthenticationSessions 78/78; Web build 0 warnings and 0 errors.
- Scope limits: `NU1900` vulnerability-feed lookup was unavailable. The synthetic authorization-policy middleware covers 401/403/200, not real JWT/controller HTTP. Real MySQL, manual browser checks, and Diego's review remain pending. No task is marked done.

Evidence: U1 is PR #158; parent spot-check 9/9 and whitespace check passed. Complete slice: 376 added/deleted lines before this evidence update.
Assessment: U1 initially medium / under_budget. Combined U1/U3 review approved and acknowledged (review-c983ebf33baae1f4, target 82b309b6); authority burned. Non-blocking R3-001: real provider query tests remain pending.
U3 verification: writer focused harness 4/4 PASS; independent focused check 4/4 PASS; initial RED was a compile failure from missing payment projection types, then the completed harness passed. Web build passed with 0 warnings/errors; NU1900 vulnerability-feed lookup unavailable. No actual JWT/controller HTTP, MySQL, or manual UI verification performed.
Next: U5 API/Web query implemented with typed deserialization of the stored result contract and minimal success/balance checks. Initial RED was a compile failure for missing types; focused tests caught and fixed nullable-number coercion, then passed 7/7. Web build: 0 warnings/errors; NU1900 vulnerability-feed lookup unavailable. The harness checks role metadata, not real JWT/controller HTTP. MySQL, manual UI, and Diego review remain pending; U5 remains in progress. Total candidate: 477 changed lines; Enzo explicitly authorized `size:exception` for U5 only, without a general size waiver. Existing test evidence is retained because source files did not change. U3 is PR #159; U2 depends on U1 delivery; U3 depends only on MVP-004. U5 is PR #160 with review fixes (try/finally on both flags; coverage notice shown only with access). Unifying Tipo/Resultado codes in the API with translation in the Web, as in #159, is deferred because it changes the contract. No merge or completion.
U5 review: approved and acknowledged (review-97d80c645b672443, target ba647908); authority burned. Non-blocking follow-up: inconsistent stored sinSaldo/positive balance display; no correction or reopening of that approved candidate. Next implementation: U2 roles with atomic persistent audit; the U5 size exception does not apply to new slices.

U2 local candidate: role replacement uses two `SaveChangesAsync` calls inside one explicit transaction, so membership and actor/UTC audit are atomic at the database transaction boundary; MySQL rollback/concurrency behavior is untested. Same-role requests are no-ops. Blazor confirms the selected role, and retries now preserve that confirmed target and role rather than reading later editable selection. Issued JWTs retain their previous role until expiry. Migration and SQL were generated but not applied. Focused role and directory harnesses passed 9/9 each; Web build passed with zero warnings/errors after the retry correction. No browser check was run. MVP-007-01 remains in progress, so U2 remains in progress. EF regeneration changed snapshot representation at `src/Api/API-Berruti/API-Berruti/Data/Migrations/BerrutiDbContextModelSnapshot.cs:1103` from `DateOnly` to `DateTime`; at base `945c2e1`, `Models/Operational/Salida.cs:6` is `DateOnly` and `Data/BerrutiDbContext.cs:142` already converts it to `DateTime` for the `date` column. The generated U2 migration only creates `auditoria_administrativa` (`20261204203920_AuditoriaAdministrativa.cs:15`), and its SQL keeps the existing `date` column; this representation drift is not a new domain change. Current delta after the UI correction: 360 authored plus 2,106 generated lines (2,466 total), above the 400-line delivery cap. Enzo explicitly authorized `size:exception` for this U2 cut only: 2,106 automatically generated EF lines and 360 manual lines, 2,466 total. Preserve all generated artifacts; local implementation commit `22b7d90`. Generated SQL keeps its trailing blank line (whitespace-check warning), without hand edits. No database application, push, merge, or task completion is authorized.

U2 review: approved and acknowledged (review-f1854357529839e8, target ec6d9e09); authority burned. Informational follow-ups: role-race conflicts may return 500; real provider rollback/no-op/concurrency proof remains pending. Proceed with U4 event recording, reusing the audit table without a migration. U6 history is a separate usable read feature if the combined cut cannot fit the normal 400-line budget.

U4 local work records successful assign/renew/suspend/reactivate operations in the existing ledger. The controller requires and forwards the authenticated `NameIdentifier`; the repository resolves that public identity to its internal actor FK and writes safe event details with UTC time. Assignment shares its existing SaveChanges transaction; renewal reuses its explicit replacement transaction; suspension now wraps its conditional state update and audit in one transaction. Repeated-state no-ops and failed writes do not create events. RED: focused harness initially observed 221/222, with a behavioral failure because missing actor still reached the service. GREEN: `AbonoAssignment` 226/226; `MySqlAbonos` build-only passed with NU1900 from unavailable vulnerability metadata. No real DB run or MySQL transaction proof was performed; `MVP-006` rules remain untouched. No history query is included (U6). U4 remains in progress pending dependencies/review. Local implementation commit 2613b8e; full slice 345 changed lines including tests/docs. No push, PR, merge, or task completion. U4 assessment: medium / under_budget at 345 lines; native review awaits the next slice boundary.

U6 local candidate adds `GET /api/administracion/auditoria` and an admin page over existing ledger rows only. The repository joins the stored actor FK to its public identity without filtering historical actors by current role or active state, and orders by UTC timestamp then stable event ID descending. DTO and UI expose only public actor/target identities, UTC date, action, resource and safe stored detail; UI/docs explicitly limit coverage to events already recorded. RED was a compile failure for the not-yet-added repository contract types. GREEN: `AdministrativeAuditHistory` 7/7 PASS; Web build 0 warnings/errors. The harness verifies metadata, safe DTO, mapping, UTC kind and empty result, not live SQL/JWT HTTP. No DB, browser or manual UI test was run; Diego review and MVP-006 manual check remain pending. U6 local implementation commit e56439b; full slice 345 changed lines including tests/docs. U6 remains in progress and no prior task is marked done.

## Required completion and scoped corrections (U7)
RF-007 and US-009 explicitly require actor/date on catalog create/update operations; their omission from the initial slices was a requirements gap, not an optional scope extension. Complete stops, segments, services and fares, including existing bulk generation paths that create those resources. Reuse the ledger and history without new schema/packages; do not add delete/calendar/account CRUD features or change MVP-006 rules.
- [ ] U7: manual stop create/update audit plus the two scoped robustness corrections, with affected tests.
- [ ] U8: segment, service and fare create/update audit plus existing bulk generation of services/segments, with affected tests.
- Route: delegated direct, multiple existing API/service/repository and test files. Base: 3583f38f04acba93c5fe160bc2c86391d91734b4; branch feature/mvp-007-07-catalogo-correcciones.
- Keep the six reviewed branches unchanged. A non-destructive follow-up avoids rewriting their descendants or expanding their existing size exceptions.
- Forecast: 500-700 authored lines, no generated changes; plan two functional cuts (U7 stop plus tiny corrections, U8 segment/service/fare and generation), measured individually including tests/docs. Do not split layers or recursively carve changes for the limit. No new size exception is authorized.
- U4/U6 native review was approved and exactly acknowledged (review-4d84b863756677e8, target b8e23ea2); authority burned. Its provider-persistence/rollback warning remains pending, not a reopened review.
- Verification: run only catalog/generation, roles and validation-report tests whose code/contracts change. No migrations applied, no DB reset, no pushes/merges and no task completion.

U7 local progress: existing Paradas POST/PUT now pass the authenticated public actor and server UTC time through Service to a repository SaveChanges that stages the ledger entry with the catalog mutation. Deletes remain unchanged and unaudited. Tramos create/update audit is deferred to U8 and is not implemented in this candidate. The scoped role-race translator recognizes EF concurrency and MySQL 1062 for the named membership key or qualified `usuario_rol.PRIMARY`; `sinSaldo` requires zero recorded balance.
Checks: `AdministrativeRoles` 18/18, `AdministrativeValidations` 8/8, `OperationalControllerValidation` 8/8, and `OperationalAdministration` 153 structural checks passed. The validation harness first failed on the positive-balance `sinSaldo` regression (7/8), then passed after the mapper guard. OperationalAdministration links its missing value/configuration sources, tests the actual ParadasService with a fake repository, and excludes the untested AbonosService source, which needs MySql.Data absent from this package-free harness. NU1900 vulnerability-feed lookup was unavailable.
Limits: no live MySQL or full HTTP/JWT pipeline run; repository atomicity is not provider-verified. No browser/manual UI applies. MVP-006 is unchanged; MVP-007-07 remains in progress pending dependencies, Diego review, and database verification. U7 is a resource-balanced subset, not completion of all catalog audit requirements; Tramos remains for U8. Candidate delta: 377 lines (Paradas and tests 213, corrections and tests 112, docs/tracking 52), under 400. Local implementation commit e0e05cb; no PR, push, merge, or task completion.

U7 implementation was committed locally as e0e05cb with evidence afcaf2a; complete cut 377 changed lines, medium / under_budget. Six earlier branch refs stay unchanged. Follow-up corrections live here to avoid rewriting their approved descendants or extending size exceptions.
U8 route: delegated direct; branch feature/mvp-007-08-auditoria-catalogo, base afcaf2a529b9c0964696c5aa68a86d4c34d764ee. Manual Tramos, Servicios and Tarifas create/update audit is implemented with tests; delete remains unaudited. Bulk generation was deferred as a separate workflow to U9 to keep this functional resource cut within 400 changed lines. No additional size exception is authorized.
U8 verification: OperationalAdministration first produced compile-red for missing actor/time signatures and recording repositories, then passed 167 structural checks. The API project builds with 0 warnings/0 errors. In-memory controllers prove missing-claim 401 and authenticated actor/server UTC forwarding; recording repositories verify audit action and public target. Real MySQL atomicity, Diego review and dependency delivery remain pending. U8 is in progress; local source commit 6750053; no bulk generation, task completion or MVP-006 changes. Current candidate: 388 changed lines including source, tests, API reference, backlog and feature evidence.

U7/U8 native review: approved and exactly acknowledged (review-539b76085255cecc, target 75534...); authority burned. Non-blocking provider-backed audit success/rollback proof remains pending; this is not a reopened review.
U9 route: delegated direct; branch `feature/mvp-007-09-auditoria-generacion`, base `f063f843a92537f9dba4ae245a5fec5e833f6bb0`. Audit one ledger event per newly generated Tramo/Servicio in the existing save; reused resources and no-op generations remain unaudited. Preserve current calendar and idempotence behavior, and no MVP-006 changes. User authorized starting while U2/U8 are still in progress; record only this start exception and do not waive completion dependencies.
U9 verification: initial compile-red after restoring local test assets showed the missing actor/time service contract and controller clock; after implementation, `RouteCatalog` passed 209/209 and the API build passed with 0 warnings/0 errors. The fake repository checks actor, UTC, safe resource details, one event per new object, and no events on reuse/no-op/validation/conflict paths; it does not prove EF/MySQL persistence or rollback. U9 remains in progress pending real MySQL verification, dependencies, and Diego review.

U9 local source commit b0328ad; independent structural review found no severe issue. Native assessment: medium / under_budget (192 changed lines), review deferred; reviewed boundary remains f063f843. No PR, push, merge, migration application or task completion.
