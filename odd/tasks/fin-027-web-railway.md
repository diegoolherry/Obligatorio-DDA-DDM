# FIN-027: local Web Railway preparation

Objective: prepare the existing InteractiveServer Web for a separate Railway service; deployment remains unverified.
Problem: no Web container or explicit trusted-proxy boundary exists.
Scope: Docker/context exclusions, fail-closed scheme forwarding, public dependency-free health, tests and deployment guide.
Constraints: no remote mutation, DB access, dependencies, API changes, authentication/purchase/location changes or assignment changes.
Backlog authority: `docs/tasks.json`, FIN-027 (Diego; reviewer Enzo), FIN-024 done. Original acceptance criteria remain authoritative: public main deployment, environment API URL, deployed interactive login/TEST purchase/location and documented manual evidence.

## Work units

- [x] F27-1 Implement container, explicit proxy trust and health (delegated; multi-file logic trigger).
- [x] F27-2 Observe RED/GREEN security and health checks plus Web purchase regression/Release build (delegated; command verification trigger).
- [x] F27-3 Document dashboard configuration, trust blocker and manual acceptance; preserve backlog ownership (delegated; implementation documentation trigger).
- [x] F27-4 Integrate current main by normal merge, preserve all backlog records and original commits, and rerun local checks (delegated; integration/verification trigger).

Delivery: single-pr, forecast 330–390 authored changed lines including this document/backlog, hard session ceiling 400. One coherent local work-unit commit, plus evidence-only commit if needed; no push/PR. Rollback removes only the eight authorized FIN-027 surfaces/changes.
Checks: WebAuthentication and WebPurchase console runners (fake HTTP/session, no DB), Release Web build, diff whitespace, JSON identity/order preservation. Runtime boundary: in-memory production proxy/health pipeline; Docker only if available. No runnable real Railway acceptance locally.

## Progress and evidence

Initial base: `36a5bf208b8e30091bfad8515f599732a819c74e`; branch `feature/fin-027-web-railway`, worktree `.atl/worktrees/fin-027`.
Observed: baseline WebAuthentication 217/217 and WebPurchase 279/279; RED missing extension CS1061, then behavior RED 277/284 with forwarding absent; GREEN WebAuthentication 284/284, WebPurchase 279/279; Release Web build 0 errors. NU1900 vulnerability-feed warning; authorized restores succeeded after initial NETSDK1004. JSON protected fields/order/unique IDs and diff whitespace PASS. Docker unavailable: image build skipped; Python convention checker excluded by authorization. Review/PR/deployment remain pending, not approved.
Work-unit commit: `d43f680` (`feat(web): prepare fail-closed Railway hosting`), 233 additions + 6 deletions = 239 authored lines against base. Slice: this feature only; evidence-only closure follows. Native assessment/review pending with parent, no approval claimed. Next: parent native risk/review flow, then human-authorized delivery. Deployment blocked until Diego establishes platform-supported proxy peer identity; never configure guessed IPs or trust-all.

## Main integration

Authorized normal merge target: `da49108078297052e9879fb95011cc4f36f0a720`; recoverable backup `refs/backups/fin-027/pre-main-20261212T113122-0300` points to `d7791d7dbbf2d1a313a015262b6d50637aefab2b`. Original implementation/evidence commits remain unchanged. Incoming main changes only troubleshooting and backlog; FIN-027 upstream is unchanged. Merge completed automatically without conflicts; all 73 records/order and every main task field except FIN-027 status/startedAt/evidence preserved. FIN-027 remains Diego/Enzo with immutable startedAt, null completion, original criteria/dependencies; code, proxy, Docker, guide and tests are byte-identical to the old candidate. No new behavior, so RED is not applicable. New integrated candidate requires parent native assessment/review; no push/PR/deployment authorized.
Historical review: the old `d7791d7` candidate received four empty native findings arrays and an acknowledged, burned approval (lineage `review-795864f816bc1833`); that approval does not cover this integration. Parent owns the new native lifecycle. Rollback boundary: this merge and integration tracking only; no code changes.
Integration checks: WebAuthentication 284/284; WebPurchase 279/279; Release Web build succeeded (0 errors, 1 NU1900 vulnerability-feed warning). No restore/install/DB/remote execution. Both staged and unstaged whitespace checks passed. Docker image/manual deployed acceptance remain unverified; Python checker excluded. Integration work-unit commit: `afbb246ab21a1ace812ae1d6cac333d8166eb9b8` (`chore(web): merge main into FIN-027`). Final main-to-feature diff: 240 additions + 6 deletions = 246 authored lines across eight files (same two-dot/three-dot tree diff; main is an ancestor). Next: parent independent verification and new native assessment/consent; no new native approval claimed.
