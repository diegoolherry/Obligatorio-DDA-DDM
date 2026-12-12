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

## Log

- L1 (Diego, 2026-12-12): "vamos a ver el deploy de blazor, enzo ya hizo una parte, la cual fue un PR q ya esta mergeado a main." Then "ahi cree un servicio en railway". Asked policy and who configures: "si igual a la api. vos".
- L2: Railway service `2249cc6e-f924-4ab1-8359-502abc270468` exists only as a STAGED change (source repo `main`, nothing else) in project `berruti-fin024`, environment `production`.
- L3: T1 evidence: RED CS1503 (old signature); GREEN WebAuthentication 285/285, WebPurchase 279/279, Release build 0 errors. gentle-ai-verify PASS S1, S2, S4; low finding (non-Production cases only on /ingreso) fixed by covering /_blazor and /_blazor/negotiate. Docker image and real Railway proxy unverified.
