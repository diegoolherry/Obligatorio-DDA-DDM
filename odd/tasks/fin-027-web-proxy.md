# FIN-027: Web proxy trust like the API, and Railway Web service

Follow-up to PR #217. Replaces the Web's explicit fail-closed proxy list with the API's Production policy, then configures the staged Railway Web service.
Backlog authority: `docs/tasks.json` FIN-027 (Diego; reviewer Enzo). Its original acceptance criteria remain authoritative.

## Specs

- S1: Web proxy trust "igual a la api": in Production, accept `X-Forwarded-Proto` (and `X-Forwarded-For`) from the immediate proxy without a known-proxy list, as `src/Api/API-Berruti/API-Berruti/Security/Authentication/ConfiguracionProxy.cs` does. Outside Production, forwarded headers are ignored and `/ingreso` and `/_blazor` still require real HTTPS.
- S2: `GET`/`HEAD /health` keeps answering 200 `Healthy` without redirect, auth, API or DB.
- S3: The parent ("vos") configures the staged Railway service: name `web`, root `src/Web/Web-App`, Dockerfile, `Api__BaseUrl`, healthcheck `/health`, 1 replica, public domain. No deploy before S1 is merged to `main`.
- S4: `docs/how-to/deploy-railway.md` §7 describes the new policy and the service configuration.

## Tasks

- T1 (S1, S2, S4): change `ConfiguracionProxy`, tests and guide; inline; independent verify (Risk item 2). Commit: b176593 + test follow-up.
- T2 (S3): configure Railway service via CLI; deploy only after merge. Commit: n/a. Staged 2026-12-12 (no deploy); domain pending until staged changes are committed.

- T3 (S1-S3): fix the Web image so it publishes `_framework/blazor.web.js`; inline; independent verify (Risk item 5). Commit: see branch fix/fin-027-web-blazor-assets.

## Log

- L1 (Diego, 2026-12-12): "vamos a ver el deploy de blazor, enzo ya hizo una parte, la cual fue un PR q ya esta mergeado a main." Then "ahi cree un servicio en railway". Asked policy and who configures: "si igual a la api. vos".
- L2: Railway service `2249cc6e-f924-4ab1-8359-502abc270468` exists only as a STAGED change (source repo `main`, nothing else) in project `berruti-fin024`, environment `production`.
- L3: T1 evidence: RED CS1503 (old signature); GREEN WebAuthentication 285/285, WebPurchase 279/279, Release build 0 errors. gentle-ai-verify PASS S1, S2, S4; low finding (non-Production cases only on /ingreso) fixed by covering /_blazor and /_blazor/negotiate. Docker image and real Railway proxy unverified.
- L4: PR #223 merged (19e828f); deployment 7887857e SUCCESS at https://web-production-e68822ce.up.railway.app. Diego: "enzo ya confirmo. Ademas el e2e lo podes hacer vos". E2E blocked: `/_framework/blazor.web.js` 404, no circuit. Cause: the SDK restores Microsoft.AspNetCore.App.Internal.Assets only when it sees .razor files (RequiresAspNetWebAssets); the Dockerfile restored with only the csproj and published with --no-restore. Reproduced locally (0 vs 1 blazor.web.js). Fix: copy sources, then publish with restore. RED 285/286 (Dockerfile source check), GREEN 286/286; WebPurchase 279/279; clean publish contains blazor.web.js.
- L5: PR #224 merged (a2bf951), deploy 5a01e957 SUCCESS, blazor.web.js 200. E2E PASS: wss 101, login, search, TEST purchase IC-16 to MP checkout, existing QR, Ubicación map, reconnection. Diego: "listo" (paid and verified QR). FIN-027 closed on docs/close-fin-027. Follow-ups proposed: UTC times shown as local, transient cold-start API errors, past departures offered.
