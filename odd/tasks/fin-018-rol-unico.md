# FIN-018 — Restringir cada usuario a un único rol

Branch `feature/fin-018-rol-unico` in worktree `.worktrees/fin-018`, from `origin/main` (`cd09df5`).
Backlog: `docs/tasks.json` FIN-018 (assignee Diego, reviewer Enzo). Collaboration texts in Spanish; code, tests and commits in English.

## Specs

- **S1 — Base y API.** Acceptance criterion: "La base y la API rechazan asignar un segundo rol a un usuario y el reinicio local siembra un único rol por cuenta." Human decision: "Índice único en usuario_rol.usuario_id" ("Se mantiene la tabla puente y se le agrega una restricción UNIQUE."). Delivered as a new EF Core migration with its generated script `scripts/database/<id>_<Nombre>.sql` (`dotnet ef migrations script <previous> <new>`; generated scripts are not hand-edited).
- **S2 — Contrato de sesión.** Human decision: "Cambiar a rol (string único)" ("El contrato es más claro, pero se rompe el actual y hay que ajustar Mobile, Web, sus validaciones y tests."). `POST /api/autenticacion/ingreso` and `GET /api/autenticacion/identidad` (and the `prueba-*` probes) return `rol` (camelCase string enum: `"pasajero"`, `"cobrador"`, `"administrador"`) instead of `roles`. The JWT carries exactly one `ClaimTypes.Role` claim. Web (`SesionCliente`, models, `EstadoSesion`) and Mobile (contract type, `AuthenticationService` validation, session accessor, `visibleTabs`, screens) consume a single role.
- **S3 — Documentación.** Acceptance criterion: "El contrato de sesión, docs/reference/api.md y docs/explanation/data-model.md reflejan la regla de rol único." Also align docs that would contradict it (`docs/reference/auth-contracts.md`, `docs/explanation/entities-explained.md`, `docs/how-to/mysql-persistence-checks.md`, `docs/how-to/web-passenger-login.md`, `docs/explanation/mvp.md`).
- **S4 — Pruebas.** Acceptance criterion: "Pruebas automatizadas cubren el rechazo del segundo rol, por tratarse de un invariante de autorización."

Design notes (agent-owned, not user requirements):
- D1: Login and identity require exactly one valid role. Zero or several role names fail through the same path the API already uses for an invalid role name (`InvalidOperationException`, no token or body issued).
- D2: Mobile accessor becomes `getRol(): RolIngreso | undefined` (undefined without a confirmed session); `visibleTabs(rol | undefined)`; the "several roles show the union" behavior from FIN-015 is removed.

## Tasks

| ID | Specs | Route | Commit |
|---|---|---|---|
| T1 | S1, S4 | worker (API) | `b43dbf7` |
| T2 | S2, S4 | worker (API, same as T1) | `62f8ab1` |
| T3 | S2 | inline (Web) | `62f8ab1` |
| T4 | S2 | worker (Mobile) | `b967fee` |
| T5 | S3 | inline (Docs) | `495ce20` |
| T6 | S1–S4 | gentle-ai-verify (Risk items 1, 2, 3) | review only |

## Log

- L1 (user, 2026-11-25): "vemos a segui. Creo que tenemos la FIN-018"
- L2 (user decisions, 2026-11-25): schema "Índice único en usuario_rol.usuario_id"; contract "Cambiar a rol (string único)"; workspace "Worktree nuevo desde origin/main".
- L3 (explore, 2026-11-25): latest migration `20261124124915_ConsumoTicket`; per-migration scripts in `scripts/database/`; only `CuentasRepository.CrearUsuarioAsync` assigns a role, called only by `Data/ReinicioLocal.cs`, which seeds one role per demo account; second-role test fits `tests/MySqlPersistence` (real MySQL); `tests/AuthenticationSessions/Program.cs:517-522` and `tests/MobileNavigation/tabs.test.mjs:26-28` assert multi-role behavior to remove.
- L4 (2026-11-25T10:20:07-03:00): FIN-018 moved to `in_progress`, area extended with Web and Mobile because of the contract change.
- L5 (T3 Web, inline): RED compile errors on `EstadoSesion.Rol`; GREEN `WebAuthentication` 184/184, `WebPurchase` 213/213, Web build 0 errors.
- L6 (T4 Mobile, worker): RED 26 failing node tests; GREEN 107/107 across six `tests/Mobile*` suites; `npm ci` + `npm run typecheck` exit 0.
- L7 (T1/T2 API, worker): index `ux_usuario_rol_usuario_id`, migration `20261125132230_UsuarioRolUnico` + generated script (trailing blank line dropped for `git diff --check`). RED MySqlPersistence `--unit` index check and AuthenticationContracts 47/58; GREEN `--unit` 19 PASS, AuthenticationContracts 58/58, AuthenticationSessions 78/78, TicketValidation 73/73, DemoAdministratorPreparation 55/55, API build 0 warnings. RED not observed for AuthenticationSessions/TicketValidation. `--mysql` NOT executed: `.local/mysql-tests.json` is human-created and absent.
- L8 (T5 Docs, inline): api.md, data-model.md, entities-explained.md, auth-contracts.md, mysql-persistence-checks.md, mobile-passenger-login.md, mvp.md; `create-auth-foundation.sql` gains `ux_usuario_rol_usuario_id` so fresh test fixtures match the migration.
- L9 (T6 verify): S1 pass, S2 pass, S4 pass by reading for `--mysql`; S3 failed on a stale `roles` line in `docs/reference/auth-contracts.md:95`, fixed with the plural wording at :21, :37, :144 and a `visibleTabs.ts` comment. Re-run: all `tests/Mobile*` 107/107, WebPurchase 213/213.
- L10 (commits): `b43dbf7` schema (1623 lines, ~1500 of them the generated `Designer.cs`), `62f8ab1` API + Web contract, `b967fee` Mobile, `495ce20` docs + backlog. One PR; the generated migration explains the size. Pending: `MySqlPersistence --mysql` run by Diego; FIN-018 stays `in_progress` until it passes and Enzo reviews.
- L11 (2026-11-29): Diego recreated `berrutiauthtests` with `create-auth-foundation.sql` (with the index) and ran `seed-auth-tests-normal.sql` (postcheck true). `MySqlPersistence --mysql` exit 0, all PASS, including "índice único rechaza un segundo rol del usuario" and "segundo rol rechazado deja intacta la membresía almacenada". Fixture consumed.
- L12 (user, 2026-11-29T16:24:26-03:00): asked "si un cobrador, un dia quiere comprar, un ticket para viajar, en un dia q no trabaje o no le toque. No podria o si? o deberia crearse otra cuenta con el rol de pasajero?". Decision: "Rol único y cuenta aparte" — a collector who travels uses a separate passenger account. Recorded in `docs/explanation/data-model.md`. No passenger registration or admin account creation exists yet (possible new task).
- L13 (2026-11-29, E2E after Diego's `reset-local-db.ps1`, three demo accounts with one role each): HTTP against https://localhost:7053 26/26 PASS (login and identidad return a single `rol`, no `roles[]`, one JWT role claim; each role 200 on its own probe and 403 on the others; cobrador 403 on `/api/tickets`; wrong password 401). Web walkthrough in ego-browser against https://localhost:7054: pasajero sees "Ubicación del servicio" and lists services; cobrador sees only public links; admin sees "Administración operativa" and "Catálogo de rutas" and opens /admin/operativa; Salir returns to "Ingresar". Mobile device run not done (covered by node suites and typecheck).
