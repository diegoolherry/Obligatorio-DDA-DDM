# FIN-042 — Remove unused administrative queries

## Objective and scope

Remove the three administrative read-only screens and their exclusive Web, API, test, and current-documentation dependencies. Preserve the other admin navigation and its role gates, audit writes and schema, ticket validation (including Mobile), and purchase/payment/synchronization/cancellation flows. The academic report receives one decision line; existing backlog records remain intact. FIN-042 stays in progress for Diego's review.

## Delivery

- Base: the local `origin/main` snapshot at `d84302b`; branch: `chore/fin-042-quitar-consultas-admin`.
- Route: delegated direct, because the dependency map and edits span Web, API, tests, and documentation. Delivery: three stacked draft PRs to `main`, with the size exception and deferral of outstanding verification until draft review approved by the user. No merge is authorized.
- Stack boundaries: [#238](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/238) (`d84302b..fb8ac2f`, 402 lines); [#239](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/239) (`fb8ac2f..6d6992f`, 460 lines), initially targeting the payment branch; audit slice follows `6d6992f` and targets the validation branch.
- No meaningful test-first RED for deleting retired contracts and their dedicated tests. Retain the existing regression suites for behavior that survives and verify the removed routes at runtime.

## Tasks

- [ ] T1 — Register FIN-042 and remove the administrative payment query end to end without changing the purchase flow.
- [ ] T2 — Remove the administrative validation query end to end without changing validation performed by the cobrador.
- [ ] T3 — Remove the administrative audit query end to end without changing audit persistence; clean up remaining references and add the report decision line.

## Acceptance and verification

Build API/Web and compare warnings to baseline; run surviving test projects that compile against the changed applications, including the MySQL regressions; verify the retired symbols and route references are absent outside allowed history; run the requested admin, purchase, and Mobile smoke checks. Keep failed, blocked, or skipped checks explicit and leave cross-review to Diego.

Current progress:

- Backlog registration: `9ab60a7`; T1 source and test removal: `fb8ac2f`. Native review of the cumulative 402-line range was granted, found no reliability findings, and was acknowledged. This does not close the remaining functional verification. T2 source and test removal: `6d6992f`; native review was granted but escalated finding `R3-001` with `unknown_causality` and ended in `native_stop_required`. This is not an approval or proof of a regression; maintainer inspection is pending. T3 is implemented locally and its commit is pending.
- Baseline and candidate: API build passed with no warnings or errors; Web build passed with the same existing `NU1900` warning and no errors.
- The lexical scan found no retired UI or live API references. Its one pre-existing match outside the allowed history is a comment in the untouched MySQL audit-write test.
- Regression: 26 projects exited 0, including `PaymentContracts` (434/434), `WebPurchase` (304/304), `PurchaseHolds` (209/209), `TicketValidation` (86/86), and `AbonoValidation` (128/128). `AuthenticationContracts` could not restore offline (`NU1101` for two uncached ASP.NET Components packages). The conventions script could not run with the available Python installations.
- A fresh isolated MySQL fixture was provisioned, but `MySqlPurchase --prepare` failed with `AuthenticationException` before any tables were created; the five dependent live-DB runs were not performed. The scratch server was stopped. `MySqlInspection` (fake connections) and `MySqlPersistence --unit` passed; these do not establish live database behavior.
- Loopback HTTP smoke: all three retired Web and three retired API paths returned 404; the retained users API required authentication (401), and Web health returned 200. Static readback confirmed the other admin links and role condition are unchanged. The authenticated Web, purchase and Mobile walkthrough has not been performed.
