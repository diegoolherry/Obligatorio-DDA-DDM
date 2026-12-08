# FIN-004 — Web seat selection

## Objective and authorized scope
Complete only the first three approved implementation slices using the existing API and professor's component/client/DTO architecture.
Base: `main` at `b779fd7ad9e74b0060a659c91c210f706e7df878`.
FIN-003 is done; MVP-008 is pending with open dependency PR #174. Record that dependency; FIN-004 cannot finish until MVP-008 is done.
No database, API, Mobile, configuration, previous branch, dependency installation, E2E, push or PR publication changes.
FIN-004 remains in progress; Diego's cross-review and complete acceptance/E2E proof remain pending.

## Delivery and limits
Strategy: local stacked branches, one per slice, each based on its predecessor; no tracker PR.
Hard limit: 400 additions + deletions per slice, including tests and this document/backlog changes.
Forecast: T1 220–330, T2 260–380, T3 180–280 changed lines; measure actual diffs before each commit.
Stop and report any blocker or limit overrun; never compress code, remove tests or silently expand scope.

## Tasks
- [x] T1 — Typed seat availability query and existing-console-harness tests. Branch: `feature/fin-004-01-seat-availability` from `main`.
- [ ] T2 — Academic 2+2 selector, independent choices per leg, `NumeroAsiento` request and conflict/remote states. Branch: `feature/fin-004-02-seat-selection` from T1.
- [ ] T3 — Stable creation key and explicit retry of an ambiguous creation, retaining the same payload. Branch: `feature/fin-004-03-idempotent-retry` from T2.
All tasks use delegated direct execution: multiple non-trivial files and preparation for writing require a bounded writer.
Each slice includes focused tests and documentation and closes with a local Conventional Commit only after observed checks.

## Acceptance and checks
Reuse API interval availability, seat choice and idempotency; do not duplicate server occupation/payment rules.
Selection is not a reservation; purchase/tickets require authoritative confirmation. Preserve existing pending/unknown/late payment behavior.
Use existing DTO/client conventions and parameter/EventCallback components; no new framework or dependencies.
Observe RED → GREEN for deterministic new behavior with the existing `tests/WebPurchase` runner.
Commands: `dotnet run --no-restore --project tests/WebPurchase/WebPurchase.csproj`; `dotnet build --no-restore src/Web/Web-App/Web-App/Web-App.csproj`; `git diff --check`.
Check JSON validity and preserve all unrelated backlog records. No DB-backed or E2E checks are authorized.
Read-only native review mode is on by default; follow candidate consent without changing the switch.

## Evidence and next step
Preflight: clean updated main; #174 is open, sharing only the backlog with the intended edits. Do not edit its layout/Mobile/configuration surfaces.
T1 implementation is present; completion remains pending until parent-owned commit/review handoff. Baseline WebPurchase was 219/219 before T1; T1 checks observed RED when the availability method was absent, then 230/230 PASS. Final `dotnet run --no-restore --project tests/WebPurchase/WebPurchase.csproj`: 230/230 PASS; `dotnet build --no-restore src/Web/Web-App/Web-App/Web-App.csproj`: success, 0 warnings/errors; `git diff --check` and JSON parse passed. The current slice is 131 changed lines before parent metadata updates; parent must record final count and commit identity.
T2/T3 remain pending. MVP-008 is still open under dependency PR #174; Diego's cross-review and the full acceptance/E2E proof remain pending. No native review or commit has been performed in this worker scope.
Next: finish the authorized T1 checks, then parent records the work-unit commit and handles review; mirror updates to Engram topic `odd/fin-004-web-seats/tasks` after each slice.
