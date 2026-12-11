# FIN-004 — Web seat selection

## Objective and authorized scope
Complete only the first three approved implementation slices using the existing API and professor's component/client/DTO architecture.
Original implementation base: `main` at `b779fd7ad9e74b0060a659c91c210f706e7df878`. Current integration target: `origin/main` at `ad5014d79144087a436b378d6de56ba5e3a6553f` (2026-12-11).
FIN-003 and MVP-008 are now `done` on current `origin/main`; MVP-008 merged as PR #174. FIN-004 still cannot finish until its remaining acceptance criteria, cross-review and end-to-end evidence are complete.
No database, API, Mobile, configuration, unrelated branch, new dependency, E2E, push or PR publication changes. Restoring already-declared dependencies is authorized. Integrate existing review follow-ups without rewriting history or implementing new behavior.
The prior local snapshot recorded FIN-004 as in progress; current `origin/main` restores it to `pending`, assigned to Diego with reviewer Enzo and null execution/completion dates. Cross-review and complete acceptance/E2E proof remain pending.

## Delivery and limits
Strategy: local stacked branches, one per slice, each based on its predecessor; no tracker PR.
Hard limit: 400 additions + deletions per slice, including tests and this document/backlog changes.
Review follow-ups are separately authorized later work, not a reopening of the consumed approved review. R1 stays in T1; existing R2 coverage (`06ad2a7`) is absorbed in T3. Normal merges propagate current main → T1 → T2 → T3 and preserve every implementation/coverage commit; the R2 branch stays unchanged.
Forecast: T1 220–330, T2 260–380, T3 180–280 changed lines; measure actual diffs before each commit.
Stop and report any blocker or limit overrun; never compress code, remove tests or silently expand scope.

## Tasks
- [x] R1 — Reject successful availability responses with missing/null seat arrays; existing runner regression tests (T1). RED: missing `asientos` was accepted because the DTO defaulted to `[]`; GREEN: 233/233 with missing/null rejected and present empty accepted.
- [x] R2 — Existing independent per-leg/conflict-reconfirmation coverage from `feature/fin-004-02b-seat-behavior-tests` (`184fe95`/`06ad2a7`) is preserved in T3; that branch is unchanged. No new RED: coverage exercises already-correct behavior.
R1 correction commit: `04b18232d19d78be44f7369612d518b83295231b`; full T1: 152 changed lines, assessment medium/under_budget. Propagated to T2 by merge `10b0833`, without rewriting existing commits.
- [x] T1 — Typed seat availability query and existing-console-harness tests. Branch: `feature/fin-004-01-seat-availability` from `main`.
- [x] T2 — Academic 2+2 selector, independent choices per leg, `NumeroAsiento` request and conflict/remote states. Branch: `feature/fin-004-02-seat-selection` from T1.
- [x] T3 — Stable creation key and explicit retry of an ambiguous creation, retaining the same payload. Branch: `feature/fin-004-03-idempotent-retry`, historically from R2, now targeting T2; implementation `818a955718ce1945566d6e995555086353f8b770`.
All tasks use delegated direct execution: multiple non-trivial files and preparation for writing require a bounded writer.
Each slice includes focused tests and documentation and closes with a local Conventional Commit only after observed checks.

## Acceptance and checks
Reuse API interval availability, seat choice and idempotency; do not duplicate server occupation/payment rules.
Selection is not a reservation; purchase/tickets require authoritative confirmation. Preserve existing pending/unknown/late payment behavior.
Use existing DTO/client conventions and parameter/EventCallback components; no new framework or dependencies.
Observe RED → GREEN for deterministic new behavior with the existing `tests/WebPurchase` runner. Current preparation only integrates existing tested behavior, so no new RED applies. The runner uses fake sessions and component checks, not a database.
Commands: `dotnet run --no-restore --project tests/WebPurchase/WebPurchase.csproj`; `dotnet build --no-restore src/Web/Web-App/Web-App/Web-App.csproj`; `git diff --check`.
Check JSON validity and preserve all unrelated backlog records. No DB-backed or E2E checks are authorized.
Read-only native review mode is on by default; follow candidate consent without changing the switch.

## Historical implementation evidence
Historical preflight (before #174 merged): clean updated main; #174 was open and shared only the backlog with the intended edits. Do not edit its layout/Mobile/configuration surfaces.
T1 implementation commit: `acac0a4b83210449bf600b7824cea2975260e8fe`; 131 changed lines against main, including tests and documentation. Baseline WebPurchase: 219/219; RED: availability method absent; GREEN: 230/230. Web-App no-restore build: 0 warnings/errors. JSON and diff checks passed; parent repeated `git diff --check`.
Historical T2: implementation `4d726d8d17d9c7ae1af2f8c0a5a1196b8c791cb0` added independent academic 2+2 choices, left SinAsiento legs unqueried/unmodified, and refreshed availability after 409 with per-leg reconfirmation. RED: missing NumeroAsiento; GREEN: 239/239 and Web build 0 warnings/errors; 313 lines against `31a21a1`. Text and ✓/× markers avoid color-only state. The original T1/T2 review was approved with two non-blocking warnings and its acknowledgement burned; later R1/R2 work does not reopen it. R1 propagated through merge `10b0833`; historical T1 assessment was medium/under_budget.
Historical R2/T3: R2 component-handler checks use reflection and fake sessions to verify independent choices, occupied-seat rejection, clearing/reloading after 409, and reconfirmation of both legs before sending. R2 GREEN: 252/252, build 0 warnings/errors; test-only 106-line slice. T3 keeps one GUID and frozen ordered-leg payload for explicit ambiguous retries, blocks busy/unauthenticated retry, releases state on definitive failure, and preserves 409 reconfirmation. RED: retry handler absent; GREEN and independent verification: 270/270 and build 0 warnings/errors. Cases include network failure, malformed 2xx, 503, frozen seats, no parallel/duplicate retry, 409 reset and fresh key. Existing client ambiguity classification was reused. Historical T3 size: 186 lines against R2; follow-up native assessment medium/under_budget. Component-handler checks do not render Blazor or prove DOM/device behavior; earlier notes about pending #174 are superseded by current main.
At that historical snapshot T2/T3 and dependency PR #174 were pending. Current prerequisites are complete; branch-specific checkboxes record implementation verification, not FIN-004 acceptance.
Next: assess each committed candidate and follow native consent; FIN-004 acceptance, cross-review and full E2E proof remain pending. Mirror: `odd/fin-004-web-seats/tasks`.

## 2026-12-11 integration preparation
The authorized delivery route is three local stacked PR-ready branches, not a tracker: T1 targets current `origin/main` (`ad5014d`), T2 targets T1, and T3 targets T2 while carrying the already-verified R2 coverage branch `06ad2a7`. Preserve every original implementation and coverage commit through normal merges; do not rewrite history or publish.

Current backlog authority from `origin/main`: FIN-003 and MVP-008 are `done` (PRs #150/#151 and #174; current-main follow-up #203). Preserve FIN-004 fields, all four acceptance criteria, dependencies and every unrelated task; only its three-line evidence changes.

T1 preparation: current main merged without code conflicts; WebPurchase **233/233**; Web-App build **0 errors, 1 NU1900 warning** (NuGet vulnerability feed unavailable). `dotnet restore tests/WebPurchase/WebPurchase.csproj` succeeded with NU1900 and changed no versioned dependency/configuration files. JSON equality/unique-ID, conflict-marker and diff checks passed. Existing implementation commits `acac0a4`/`04b1823` remain ancestors. Native assessment/review is deferred to the parent; no publication or acceptance is implied.

T2 preparation: T1 `15a73fd0cc9b6759626f0eae58bd05a86fe26091` merged normally; only the ODD document conflicted. Existing T2 code/tests preserved; WebPurchase **242/242**, Web-App build **0 errors, 1 NU1900 warning**, JSON/unique-ID/conflict-marker and slice/worktree diff checks passed. Native review and publication remain pending.

T3 preparation: T2 `04f5f12fc0f58a52493af62edadacd99175d8f18` merged normally; conflicts were limited to backlog/ODD documentation. WebPurchase **270/270**; Web-App build **0 errors, 1 NU1900 warning**; JSON/unique-ID/conflict-marker and slice/worktree diff checks passed. All original T1/T2/R2/T3 commits and tests remain; T3 now includes the R2 coverage within PR 3. Native assessment is not run by this worker. FIN-004 stays pending; Enzo cross-review, manual UI, E2E and TEST-payment evidence remain pending.

Per-PR budget is 400 additions plus deletions across code, tests, `docs/tasks.json`, and this document. Each slice keeps its component tests and current verification evidence. Planned titles: “FIN-004: consultar disponibilidad de asientos en Web”; “FIN-004: seleccionar asientos por tramo en Web”; “FIN-004: conservar la solicitud al reintentar una compra”. Publication, GitHub writes, E2E, database work, new functionality and test deletion are out of scope.

## Key learnings
1. `origin/main` now marks both FIN-003 and MVP-008 complete, so FIN-004's dependency evidence must reflect the merged prerequisites rather than the earlier open-PR state.
2. PR #197 restored FIN-004 to `pending` with Diego assigned and Enzo reviewing; preserving those fields avoids carrying stale local in-progress metadata forward.
