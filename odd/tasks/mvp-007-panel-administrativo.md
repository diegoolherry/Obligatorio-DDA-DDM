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
  Route: delegated direct; mutation, atomic audit persistence and tests. Depends on U1 delivery.
- [ ] U3 / MVP-007-03: administrative payment/validation queries with explicit historical coverage and UI states.
  Route: delegated direct; API/Web query behavior and focused tests.
- [ ] U4 / MVP-007-04: audit existing administrative abono operations and expose the audit history.
  Route: delegated direct; minimal instrumentation only, no MVP-006 rule changes. Depends on audit persistence.

## Acceptance and verification
Each slice includes its behavior, tests and contract documentation. Run deterministic focused tests RED → GREEN where applicable.
Prove API authorization (401/403/admin), safe DTOs, and actor attribution for mutations; no actor supplied by the browser.
Run only affected builds/tests. Manual UI checks, real MySQL checks and Diego's cross-review remain explicitly pending until observed.
Do not run MVP-006's manual camera check. Preserve its task/document unchanged.

## Progress and next step
U1 is implemented as a read-only API/Blazor directory. MVP-007 remains pending and MVP-007-01 remains in progress; neither is done. The local rebase for PR #158 is complete and awaits Diego's cross-review and authorization to publish the rebased commit.
Current route reuses U1's delegated implementation and rebase; no new task file was created.

- Fresh verification: `dotnet run --project tests/AdministrativeDirectory/AdministrativeDirectory.csproj --no-restore` — 9/9; `dotnet build src/Api/API-Berruti/API-Berruti.slnx --no-restore` — 0 warnings, 0 errors; `dotnet build src/Web/Web-App/Web-App.slnx --no-restore` — 0 warnings, 0 errors.
- Pending: AuthenticationSessions, authenticated HTTP and controller requests, MySQL, manual browser/E2E checks, and Diego's cross-review. The synthetic authorization-policy middleware test covers 401/403/200, not real requests through authentication and the controller. No task is marked done.
- Historical environment note (pre-rebase): `NU1900` vulnerability-feed lookup was unavailable; the current builds reported no warnings.

Evidence: PR #158; implementation commit `e4f333358cd24b235b38d32cc8b0568b0cefd1c7`. The local rebase is complete; this rebased commit has not been pushed and awaits Diego's cross-review and authorization to publish.
Historical assessment (pre-rebase): native mode on; committed slice assessed medium / under_budget (377 lines); no native review started or approval claimed.
Next: Diego's cross-review and authorization to publish the rebased commit, followed by pending manual browser/MySQL checks. No merge or receipt exists. U2 depends on U1 delivery; U3 can proceed independently.
