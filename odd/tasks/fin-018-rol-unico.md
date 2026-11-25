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
| T1 | S1, S4 | worker (API) | — |
| T2 | S2, S4 | worker (API, same as T1) | — |
| T3 | S2 | inline (Web) | — |
| T4 | S2 | worker (Mobile) | — |
| T5 | S3 | inline (Docs) | — |
| T6 | S1–S4 | gentle-ai-verify (Risk items 1, 2, 3) | — |

## Log

- L1 (user, 2026-11-25): "vemos a segui. Creo que tenemos la FIN-018"
- L2 (user decisions, 2026-11-25): schema "Índice único en usuario_rol.usuario_id"; contract "Cambiar a rol (string único)"; workspace "Worktree nuevo desde origin/main".
- L3 (explore, 2026-11-25): latest migration `20261124124915_ConsumoTicket`; per-migration scripts in `scripts/database/`; only `CuentasRepository.CrearUsuarioAsync` assigns a role, called only by `Data/ReinicioLocal.cs`, which seeds one role per demo account; second-role test fits `tests/MySqlPersistence` (real MySQL); `tests/AuthenticationSessions/Program.cs:517-522` and `tests/MobileNavigation/tabs.test.mjs:26-28` assert multi-role behavior to remove.
- L4 (2026-11-25T10:20:07-03:00): FIN-018 moved to `in_progress`, area extended with Web and Mobile because of the contract change.
- L5 (T3 Web, inline): RED compile errors on `EstadoSesion.Rol`; GREEN `WebAuthentication` 184/184, `WebPurchase` 213/213, Web build 0 errors.
- L6 (T4 Mobile, worker): RED 26 failing node tests; GREEN 107/107 across six `tests/Mobile*` suites; `npm ci` + `npm run typecheck` exit 0.
- L7 (T1/T2 API, worker): index `ux_usuario_rol_usuario_id`, migration `20261125132230_UsuarioRolUnico` + generated script (trailing blank line dropped for `git diff --check`). RED MySqlPersistence `--unit` index check and AuthenticationContracts 47/58; GREEN `--unit` 19 PASS, AuthenticationContracts 58/58, AuthenticationSessions 78/78, TicketValidation 73/73, DemoAdministratorPreparation 55/55, API build 0 warnings. RED not observed for AuthenticationSessions/TicketValidation. `--mysql` NOT executed: `.local/mysql-tests.json` is human-created and absent.
- L8 (T5 Docs, inline): api.md, data-model.md, entities-explained.md, auth-contracts.md, mysql-persistence-checks.md, mobile-passenger-login.md, mvp.md; `create-auth-foundation.sql` gains `ux_usuario_rol_usuario_id` so fresh test fixtures match the migration.
