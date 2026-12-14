# FIN-042 closure evidence and academic report refresh

Branch `docs/fin-042-cierre-e-informe`. Verify merged `main` (753f0c9) after PRs #238-#240, resolve R3-001,
then refresh `docs/project-report.md`. `docs/tasks.json` stays the status authority.

## Specs

- S1: "comprobar el main resultante, no simplemente confiar en los resultados de la rama local combinada. Repetir los builds, las pruebas relevantes, MySQL y los recorridos de compra, Mobile y administración."
- S2: "la revisión del PR #239 dejó registrado un bloqueo de fiabilidad R3-001 que debe resolverse."
- S3: "Después actualizar FIN-042 y registrar la revisión cruzada." Cross review belongs to Diego (reviewer); never invent it.
- S4: "actualizar el informe completo, no solamente la fecha." The report still says last update 2026-11-19, a 42-task backlog, and that QR, validation, abonos and deploys are missing.

## Tasks

- T1 (S1) Builds + all test projects on main worktree `.worktrees/verify-main` — inline/background — commit: n/a
- T2 (S1) MySQL-backed checks and loopback checks of retired routes + surviving flows — inline — commit: n/a
- T3 (S2) Diagnose R3-001 on main — explorer — commit: n/a
- T4 (S3) Update FIN-042 in docs/tasks.json with evidence; done only after Diego's cross review — inline — commit: pending
- T5 (S4) Rewrite docs/project-report.md against current backlog and merged PRs — worker — commit: pending

## Log

- L1 (user, 2026-12-14): "1. FIN-042 todavía no tiene cierre verificable … Mi recomendación: comprobar el main resultante, no simplemente confiar en los resultados de la rama local combinada. Repetir los builds, las pruebas relevantes, MySQL y los recorridos de compra, Mobile y administración. Después actualizar FIN-042 y registrar la revisión cruzada. … 2. Informe académico desactualizado … docs/project-report.md todavía dice que su última actualización es el 19 de noviembre y conserva el estado de un backlog de 42 tareas. También afirma que faltan QR, validación, abonos y despliegues, pese a que ahora están implementados y tienen pruebas documentadas. … Mi recomendación: actualizar el informe completo, no solamente la fecha. … resuelvo rapido"
- L2: local main was behind origin; fast-forwarded to 753f0c9 after removing a stale 0-byte `.git/index.lock` from 2026-12-13 21:48 (no git process running).
- L3 (user): "ya revise FIN-042, asi que pasa a done. Recorrido en mobile ya esta."
- L4 (user decision `close_mysql_pending`): close FIN-042 to done with live MySQL tests explicitly pending (test credentials not available; MySQL267 running).
- L5: job-1 on main 753f0c9: 32 test projects, 29 exit 0 without args; AuthenticationSessions, DemoAdministratorPreparation, MySqlPersistence require a mode flag (rerun with --unit in job-2). R3-001 text is not on GitHub; `git diff fb8ac2f 6d6992f -- src/Api` is pure deletion (181 lines) of the AsNoTracking admin read query, its controller/DTO/service and two DI lines; `ValidacionesProcesadasRepository`/`TicketsService` validation write path untouched.
