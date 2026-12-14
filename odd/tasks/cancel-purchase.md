# Cancel active purchase

## Objective
Cancel the active Mobile purchase, release its reserved seats after authoritative cancellation, and allow a fresh purchase.

## Scope and constraints
User explicitly requested seat release and repurchase. Add authenticated owner-scoped API cancellation and confirmed Mobile cancellation. Reuse hold expiration, locking, reconciliation and provider idempotency. Preserve payment/attempt history. Block ambiguous, processing, paid or refund-pending cancellations; no automatic refunds, Web UI changes, dependencies, migrations or publishing. docs/tasks.json remains authoritative; no academic backlog completion is claimed.

## Delivery
Route: delegated direct; cross-layer logic requires a bounded writer and independent verifier. One coherent work unit; forecast approximately 350–400 authored lines including tests/docs, uncertain. Strategy: ask-on-risk; if actual changes exceed approximately 400 authored lines, obtain delivery strategy before committing. Base: a86c634. Branch: funcionalidad/cancelar-compra (renamed at the user's request). Native mode confirmed on by default using approved elevated read. Risk assessment returned high/unassessable because untracked inventory requires declaration; review due.

## Tasks
- [ ] CANCEL-01 — Implement and verify the complete cancellation cut.
  - Owner-only cancellation, repeated request safety, serialization against payment creation and confirmation.
  - Release reservations with no payment; known unpaid provider orders need verified cancellation. Generic Pending is not proof of raw provider created status.
  - Unsafe payment states retain tracking and report failure, never false success/release.
  - Mobile confirmation/busy/error/retry states; reset only after server success; permit new purchase.
  - Observe deterministic RED then GREEN; document any rendering-runner exception.
  - Checks: dotnet run --project tests/PaymentContracts/PaymentContracts.csproj; dotnet run --project tests/PurchaseHolds/PurchaseHolds.csproj; node --test tests/MobilePurchase/*.test.mjs; npm run typecheck from src/Mobile; applicable conventions; independent auth/payment/concurrency verification and parent spot check.

## Publication authorization
User requested uploading this branch to the existing GitHub repository after asking for its Spanish name. Deliver as one coherent branch (`single-pr` strategy); no merge or PR creation requested. The approximately 417-line implementation remains together with its tests rather than splitting coupled cancellation and payment safety behavior. Upload is authorized using the existing configured Git credentials. Runtime/native rendering and live DB/provider checks remain explicitly unverified; deterministic suite evidence is recorded below. Rollback boundary: this feature's API cancellation endpoint/transaction, stale-snapshot protection, provider retry handling, Mobile cancellation UI/service, and their tests/docs; no schema migration is involved.

## Progress and evidence
Implementation and bounded correction completed; no commit. Writer observed RED then GREEN for live-hold rejected eligibility, already-canceled provider retry after lost response, and missing local Mobile callback. Final writer checks: PurchaseHolds 205/205; PaymentContracts 381 checks; PurchaseCancellation 16/16; Mobile 25/25; API build zero warnings/errors; diff-check clean. Independent verifier reran Mobile 25/25 and PurchaseCancellation 16/16 and found no remaining concrete blocker; previous full suites also passed independently. Parent spot check Mobile 25/25 and diff-check passed. NU1900 vulnerability-feed warnings occurred on independent .NET runs. Typecheck blocked by unchanged react-native-maps import resolution; conventions script unavailable (python.exe access denied; py absent). No native rendering, DB transaction interleaving/release-repurchase integration, or live provider verification performed. Approximately 417 authored lines, including new suite; ask-on-risk delivery decision pending before commit. Native review on by default; untracked-inventory assessment high/unassessable and due. Task remains open for delivery decision, final review, and commit evidence.

Nota (2026-12-13): la parte de API de esta tarea quedó reemplazada por FIN-041 (#234); se conservó el código Mobile de #233.
