# FIN-050 — Builds and tests in CI on every PR

Backlog task FIN-050 (`docs/tasks.json`). One branch, `ci/fin-050-pruebas-ci`, one PR, from `origin/main` at `4048572`.

## Specs

- S1 «Hoy .github/workflows/docs-validation.yml solo valida el JSON del backlog y los espacios. Dejalo como está y agregá un workflow nuevo que:» «Corra en cada PR a main, en push a main y a mano.»
- S2 «Compile API y Web en Release, con las advertencias como error.»
- S3 «Corra todas las suites .NET offline, el typecheck de Mobile y las suites Node.»
- S4 «Corra las suites MySQL contra una instancia descartable, siempre incluidas las de autorización, pagos, QR, abonos y concurrencia.»
- S5 «Muestre qué suite falló, siga con las demás y termine en error.»
- S6 «Falle si una carpeta de tests/ no se ejecuta ni está excluida con un motivo. FIN-045 va a sumar tests/WebCounter: debe quedar cubierta sola.»
- S7 «Use permisos mínimos, sin secretos ni pull_request_target, con timeouts y cancelación de corridas viejas. Que gaste pocos minutos.»
- S8 «No cambies pruebas ni código de producto: si algo falla en Linux, informá la causa.»
- S9 «Agregá FIN-050 al final de docs/tasks.json (sin FIN-049), una guía corta en docs/how-to/pruebas-en-ci.md enlazada desde docs/README.md y odd/tasks/fin-050-pruebas-ci.md.»
- S10 «Es un cambio de CI: pedí verificación independiente. Al terminar abrí el PR y comprobá la corrida real en GitHub. No hagas el merge.»
- S11 «Otras sesiones trabajan en FIN-045 (berruti-reglas) y FIN-049 (berruti-vehiculo-ruta). No toques sus worktrees ni sus instancias de MySQL.»

## Design constraints

- Suites are found by scanning `tests/`, not by a list of what to run. A suite that needs MySQL and has no declared MySQL recipe fails the check; it must never pass by printing its `--plan`.
- A suite that ends with exit 0 but skipped its tests is not a pass (`standing-flow.test.mjs` skips itself without `npm ci`).
- `tests/ApiLocalEnv` and `tests/LocalMigrationDiagnostics` need Windows (`powershell.exe`, `ComSpec`, CRLF output). Exclude them with that reason.
- Database passwords are throwaway values generated inside the run, never repository secrets.

## Tasks

- [x] T1 Workflow, suite runner, guide and backlog entry (S1-S9, S11). Route: `gentle-ai-worker`. Commits: 14a6d3f and the verification fixes that follow it.
- [ ] T2 Independent verification (S1-S11). Route: `gentle-ai-verify`.
- [ ] T3 PR and real GitHub run (S10). Route: parent.

## Log

- L1 (2026-12-30) Original request: «Tomá FIN-050: correr builds y pruebas en CI en cada PR. Worktree y rama ya creados desde origin/main, limpios. Usá solo ese worktree: C:/Users/User/AppData/Local/Temp/berruti-ci (rama ci/fin-050-pruebas-ci). Otras sesiones trabajan en FIN-045 (berruti-reglas) y FIN-049 (berruti-vehiculo-ruta). No toques sus worktrees ni sus instancias de MySQL. Hoy .github/workflows/docs-validation.yml solo valida el JSON del backlog y los espacios. Dejalo como está y agregá un workflow nuevo que: 1. Corra en cada PR a main, en push a main y a mano. 2. Compile API y Web en Release, con las advertencias como error. 3. Corra todas las suites .NET offline, el typecheck de Mobile y las suites Node. 4. Corra las suites MySQL contra una instancia descartable, siempre incluidas las de autorización, pagos, QR, abonos y concurrencia. 5. Muestre qué suite falló, siga con las demás y termine en error. 6. Falle si una carpeta de tests/ no se ejecuta ni está excluida con un motivo. FIN-045 va a sumar tests/WebCounter: debe quedar cubierta sola. 7. Use permisos mínimos, sin secretos ni pull_request_target, con timeouts y cancelación de corridas viejas. Que gaste pocos minutos. No cambies pruebas ni código de producto: si algo falla en Linux, informá la causa. Agregá FIN-050 al final de docs/tasks.json (sin FIN-049), una guía corta en docs/how-to/pruebas-en-ci.md enlazada desde docs/README.md y odd/tasks/fin-050-pruebas-ci.md. Es un cambio de CI: pedí verificación independiente. Al terminar abrí el PR y comprobá la corrida real en GitHub. No hagas el merge.»
- L2 (2026-12-30) Independent verification of 14a6d3f: fix needed. An empty `offline` or `corridas` list left a suite unrun and the run green (S4, S6). Fixed with regression tests, plus partly run folders, blank .NET output, NU1900, a per-suite time limit and an incremental summary.
- L3 (2026-12-30) `tests/MySqlInspection/cli.test.mjs:95` expects 17 PASS and gets 19 on Windows and on `origin/main`: commit b43dbf7 added two checks without updating it. S8 forbids changing tests here, so it stays red and is reported.
