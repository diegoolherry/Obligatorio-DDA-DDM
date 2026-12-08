# FIN-004 — Web seat selection

## Objective and authorized scope
Complete only the first three approved implementation slices using the existing API and professor's component/client/DTO architecture.
Base: `main` at `b779fd7ad9e74b0060a659c91c210f706e7df878`.
FIN-003 is done; MVP-008 is pending with open dependency PR #174. Record that dependency; FIN-004 cannot finish until MVP-008 is done.
No database, API, Mobile, configuration, unrelated previous branch, dependency installation, E2E, push or PR publication changes. The user now authorizes incorporating the review follow-ups into the corresponding FIN-004 slices, without rewriting history.
FIN-004 remains in progress; Diego's cross-review and complete acceptance/E2E proof remain pending.

## Delivery and limits
Strategy: local stacked branches, one per slice, each based on its predecessor; no tracker PR.
Hard limit: 400 additions + deletions per slice, including tests and this document/backlog changes.
Review follow-ups are separately authorized later work, not a reopening of the consumed approved review. Integrate R1 into T1 and try R2 in T2; use an additional slice only if a cohesive correction cannot fit. Propagate T1 to T2 by a normal merge, preserving existing commits.
Forecast: T1 220–330, T2 260–380, T3 180–280 changed lines; measure actual diffs before each commit.
Stop and report any blocker or limit overrun; never compress code, remove tests or silently expand scope.

## Tasks
- [x] R1 — Reject successful availability responses with missing/null seat arrays; existing runner regression tests (T1). RED: missing `asientos` was accepted because the DTO defaulted to `[]`; GREEN: 233/233 with missing/null rejected and present empty accepted.
- [x] R2 — Exercise independent per-leg choices and conflict reconfirmation through the existing runner, without E2E. Additional branch: `feature/fin-004-02b-seat-behavior-tests` from T2 because the cohesive checks exceeded T2's remaining budget. Coverage-only; no meaningful RED because existing component behavior already matched these cases.
R1 correction commit: `04b18232d19d78be44f7369612d518b83295231b`; full T1: 152 changed lines, assessment medium/under_budget. Propagated to T2 by merge `10b0833`, without rewriting existing commits.
- [x] T1 — Typed seat availability query and existing-console-harness tests. Branch: `feature/fin-004-01-seat-availability` from `main`.
- [x] T2 — Academic 2+2 selector, independent choices per leg, `NumeroAsiento` request and conflict/remote states. Branch: `feature/fin-004-02-seat-selection` from T1.
- [x] T3 — Stable creation key and explicit retry of an ambiguous creation, retaining the same payload. Branch: `feature/fin-004-03-idempotent-retry` from R2; implementation commit `818a955718ce1945566d6e995555086353f8b770`.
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
T1 implementation commit: `acac0a4b83210449bf600b7824cea2975260e8fe`; 131 changed lines against main, including tests and documentation. Baseline WebPurchase: 219/219; RED: availability method absent; GREEN: 230/230. Web-App no-restore build: 0 warnings/errors. JSON and diff checks passed; parent repeated `git diff --check`.
T1 native assessment: medium, under_budget; review is not due yet. T2 implementation adds per-leg academic 2+2 seat choices before attempt creation, leaves SinAsiento legs unqueried and unmodified, and refreshes availability after 409 while requiring each leg to be reconfirmed. T2 RED: missing NumeroAsiento DTO property; GREEN: WebPurchase 239/239. Visible ✓/× markers and text summaries distinguish choices without color alone. Web-App no-restore build: 0 warnings/errors; diff check passed. T2 is 310 changed lines and verified but remains unchecked pending parent commit/review. T3, MVP-008 dependency PR #174, Diego's cross-review and full acceptance/E2E proof remain pending.
T2 implementation commit: `4d726d8d17d9c7ae1af2f8c0a5a1196b8c791cb0`; verified 239/239 WebPurchase and no-restore Web build with 0 warnings/errors. Parent repeated diff check. Final slice count including this evidence: 313 lines against T1 tip `31a21a1`.
R2 component-logic checks invoke the existing `CompraItinerario` handlers by reflection with the existing fake session; they verify separate per-leg choices, ignore occupied choices, clear/reload choices after 409, block a request after only one leg is reconfirmed, and send both reconfirmed seats after the second leg is confirmed. WebPurchase: 252/252; Web-App no-restore build: 0 warnings/errors; `git diff --check` passed. RED/GREEN is not applicable: this adds coverage for already-correct behavior and makes no production change. The direct handler test does not render Blazor or verify DOM/device behavior. R2 is a 99-line test-only diff before this task-document update; parent owns commit and native assessment.
R2 implementation commit: `184fe957f43413a8c46c64daf8b2f671767ca528`; final additional slice including this evidence: 106 lines against T2 tip `fb09c86`. Revised full slice sizes: T1 152, T2 319. New delta assessment: medium/under_budget; native review is not yet due for the follow-up range.
Original T1/T2 native review: approved with two non-blocking warnings; exact acknowledgement burned its authority. Both warnings are now addressed by separately authorized later work (R1 in T1 and R2 in its additional slice). That consumed candidate must not be reopened.
T3 creates one GUID and frozen ordered-leg payload per creation action, sends both on the existing POST, and preserves them for the explicit retry only while the result is ambiguous; a definitive failure releases them, and 409 retains T2's seat refresh/reconfirmation flow. The retry handler is blocked while busy and ignores seat changes; successful retry stores the returned attempt and continues the existing quote flow. The session's existing logout navigation leaves the search page, so the pending component-only state is not shared with a later login; retry also requires an authenticated session. Baseline WebPurchase: 252/252; RED: explicit retry handler absent; GREEN: 270/270, including same-key/body retries after network failure, malformed successful response without attempt ID, and HTTP 503; frozen seats, no parallel retry, no duplicate after success, 409 reset and fresh key. `CompraCliente` already classifies invalid 2xx attempt responses, 5xx and unknown transport status as `Ambiguo`, so no additional production change was needed. Web-App no-restore build: 0 warnings/errors; `git diff --check` passed. T3 is implementation-complete only; parent owns commit and native assessment. Current T3 delta is 172 lines before this task-document update, including 120 lines of new untracked files. Component-handler tests do not render Blazor or verify browser/device behavior. FIN-004 acceptance, Diego's cross-review, E2E proof and MVP-008 dependency remain pending. Mirror: `odd/fin-004-web-seats/tasks`.

## Final implementation snapshot
Earlier intermediate counts and pending-commit notes above are historical; this snapshot records the verified local outcome.
T1/R1: `feature/fin-004-01-seat-availability`, tip `04b1823`, 152 changed lines against main.
T2: `feature/fin-004-02-seat-selection`, tip `fb09c86`, 319 changed lines against revised T1.
R2: `feature/fin-004-02b-seat-behavior-tests`, tip `06ad2a7`, 106 changed lines against T2; no meaningful RED for coverage-only work.
T3: `feature/fin-004-03-idempotent-retry`, implementation `818a955`, 186 changed lines against R2; baseline 252, RED missing retry handler, GREEN 270.
Independent functional verification on `818a955`: WebPurchase 270/270 PASS, no-restore Web build 0 warnings/errors, diff check PASS; no failures. Parent also repeated diff/JSON checks.
Latest native follow-up assessment: medium/under_budget (301 changed lines from last reviewed boundary `9af72f6` at `818a955`); no new review due. The original approved review is closed, not reopened.
All four slices include tests/documentation and remain individually within 400 lines. No E2E, DOM/device, real payment-provider or database execution was performed; handler tests use the existing fake session.
FIN-004 remains in progress with MVP-008/#174, full acceptance/E2E evidence and Diego's cross-review pending. No push or PR was published.
Next: human review of the local slices; await explicit authorization before publication or E2E work. Mirror: `odd/fin-004-web-seats/tasks`.
