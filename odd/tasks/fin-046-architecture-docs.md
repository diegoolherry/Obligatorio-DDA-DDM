# FIN-046 architecture documentation (docs as code)

Branches `docs/fin-046-01-arquitectura`, `docs/fin-046-02-referencia`, `docs/fin-046-03-funcionalidades`, `docs/fin-046-04-seguridad-mapa` (PRs #245-#248, each based on the previous; first on `main`), from `origin/main` 6422ca7. Fill the gaps of the existing Diátaxis docs
with C4, ADRs, security, operations and per-feature documents grounded in code; link to what already exists.

## Specs

- S1 (request): `/skill:architecture-docs init` — "Map the repository and create the structure, the index and every document it can ground in code."
- S2 (user choice) Layout: "Inside the current Diátaxis folders" — "docs/explanation/{architecture,adr,security,features}, docs/reference/{glossary,config,errors}; one structure, follows AGENTS.md".
- S3 (user choice) Scope: "Everything in the plan" — "All areas and all seven features; the largest review, split into several PR-sized slices".
- S4 (user choice) Base: "main" — "Independent PR; FIN-043 emails and FIN-044 password recovery get documented once they merge".
- S5 (user choice) Stale docs: "Yes, fix them in the same work" — "Correct the README status and the broken link, and mark superseded data-model sections as stale without deleting them".
- S6 (skill rules, apply to every document):
  1. Ground every statement: name the file, symbol or command. Never describe code you have not opened.
  2. Never invent numbers or policy (SLOs, retention, limits, roles, costs, compliance). If neither code, config nor existing docs say it, write `TBD (owner: …)` and the question under `## Preguntas abiertas`.
  3. Mark anything deduced rather than read as `> Inferido: …`.
  4. Generated files start with a generated marker and say how to regenerate them.
  5. One fact, one place: link instead of copying. Do not repeat `docs/reference/api.md`, `requirements.md`, how-to guides or task statuses from `docs/tasks.json`.
  6. Diagrams: Mermaid in fenced blocks, only `flowchart`, `sequenceDiagram`, `stateDiagram-v2`, `erDiagram`, `classDiagram`. C4 levels use `flowchart` with subgraphs. One idea per diagram, under ~25 nodes, no emoji.
  7. Documents in Spanish (Rioplatense technical register, like the neighbouring docs), concise. Identifiers, file names and commands stay as in the code.
  8. Never include secrets, connection strings, real personal data or demo passwords.
- S7 Front matter on every new document (not on generated files):
  `title`, `owner`, `sources` (narrow repo-relative globs of the described code), `verified: 6422ca7`, `status: current`. Owner is `TBD` unless an existing source names one.
- S8 Feature folders, under `docs/explanation/features/<name>/`: `README.md` (what it does, who uses it, C4 level 3 flowchart, external dependencies), `data.md` (`erDiagram` + data dictionary: field, type, meaning, valid values, units, who writes it; for money: currency, precision, rounding rule and where), `states.md` (one `stateDiagram-v2` per entity with a lifecycle, each transition with trigger and guard, plus a table of the code that performs it), `flows.md` (`sequenceDiagram` per critical flow including failure paths and retries). Skip a file with no material and say so in the feature README. Entity ownership: a table is documented in one feature only; others link to it.
- S9 Contradictions between code, docs and stated intent are reported as findings, not silently resolved. No source code changes.

## Tasks

- [x] T1 (S1) Register FIN-046 in `docs/tasks.json` — worker — commit: f829712
- [x] T2 (S2, S6, S7) `docs/explanation/architecture/{c4-context,c4-containers,deployment}.md` — worker — commit: 4a29554
- [x] T3 (S2, S6, S7) `docs/explanation/adr/NNNN-*.md` from `docs/project-report.md` §4 decisions; alternatives only where a source records them — worker — commit: e7f1b33
- [x] T4 (S2, S6, S7) `docs/reference/{configuration,errors,roles-permissions}.md`, and `docs/reference/openapi.json` generated if the API starts without real secrets or a database — worker — commit: 1344afe
- [x] T5 (S2, S6, S7) `docs/explanation/security/{data-classification,threat-model}.md` (STRIDE per trust boundary); `threat-model.md` is not published (see L7) — worker, after T4 — commit: 6869834
- [x] T6 (S3, S6-S8) Feature `compra-y-pagos` (itinerary search, quote, seat hold, payment, confirmation, cancellation, refund) — worker — commit: b55cc21
- [x] T7 (S3, S6-S8) Features `tickets-y-validacion` and `abonos` — worker — commit: 65cd13b
- [x] T8 (S3, S6-S8) Features `catalogo` (routes, schedules, calendar, service generation, vehicles, stops, fares) and `ubicacion` — worker — commit: 929b011
- [x] T9 (S3, S6-S8) Features `cuentas-y-acceso` (sign-in, registration, JWT, roles, user directory, admin audit) and `asistente` — worker — commit: bbad316
- [x] T10 (S1, S2, S5) `docs/reference/glossary.md`, `docs/README.md` map, link from root `README.md`, stale fixes in `README.md` and `docs/explanation/data-model.md` — worker, after T2-T9 — commit: 1f5e0b8
- [x] T11 (S1, S6) `docs-check.mjs` clean for new documents, claims spot-checked against code, links resolve — parent — commit: this document

Delivery: strategy `ask-on-risk`; forecast is well over 400 lines. Each task is one commit and a possible PR slice; ask how to slice before publishing.

## Log

- L1 (original request, verbatim): `/skill:architecture-docs` followed by `init`. 2026-12-23.
- L2 User answered the plan questions on 2026-12-23; answers quoted in S2-S5.
- L3 `FIN-045*` is already used by branch `docs/fin-045-plan-venta-agencia`, so this task takes `FIN-046`.
- L4 T11 evidence (2026-12-23): docs-check.mjs reports no broken link, stale document or Mermaid issue; only the 27 pre-existing documents lack front matter. Mermaid 11 parser: 57 diagrams, 0 invalid. js-yaml: 48 front matter blocks valid, all `verified: 6422ca7`. Spot-checked against code: role attributes of the 28 controllers, payment reconciliation, seat occupancy, ticket cache, ticket consumption, catalogue vehicle loss, OpenRouter payload. No runtime flow was executed.
- L5 Findings are recorded in the `## Hallazgos` section of each document; no source code was changed. Pending: Enzo's cross review, owners, and PR slicing before publishing.
- L6 (user, choice): «Publicar FIN-046 en PRs encadenados (recomendado)». Delivered as four chained PRs, #245-#248.
- L7 (user, choice): «Publicar sin el modelo de amenazas (recomendado)». The threat model stays local, unpublished.
- L8 (2026-12-26): Diego approved and closed FIN-046; PRs #245-#248 merged.
