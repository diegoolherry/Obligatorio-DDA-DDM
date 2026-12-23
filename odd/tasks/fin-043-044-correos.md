# FIN-043 / FIN-044 — Transactional emails (simulated)

Backlog tasks FIN-043 and FIN-044 (`docs/tasks.json`). Branches: `feat/fin-043-correos-compra`, then `feat/fin-044-recuperar-contrasena` stacked on it.
Sending is simulated: no provider, no new dependency, no background process.

## Specs

- S1 Outbox: «Tabla `correo_saliente`, única por tipo y compra/pago.» «Queda en estado *Simulado*; no se envía nada.»
- S2 Exactly once: «El correo de compra o devolución se guarda en la misma transacción: ni se pierde ni se duplica.» A rolled-back confirmation leaves no email; retries and concurrent synchronizations never duplicate it.
- S3 Purchase email: backlog «recorrido, horarios, asientos, importe y enlace a «Mis compras», sin incluir códigos QR»; approved design «El correo de compra enlaza a "Mis compras", sin QR adentro.»
- S4 Refund email: one notice when the refund is first confirmed. Known, accepted limit: «La devolución se detecta recién cuando el pasajero sincroniza el pago, como hoy.»
- S5 Recovery token: «Token aleatorio, un solo uso, vence a los 30 minutos.» «En la base solo se guarda su hash.» «Pedir otro anula el anterior; mínimo 1 minuto entre pedidos.»
- S6 No enumeration: «Misma respuesta exista o no la cuenta.» Also the same when throttled or the account is inactive.
- S7 Link exposure: «En desarrollo, el enlace aparece en la consola de la API.» «En Railway queda deshabilitada hasta tener proveedor real.» The raw token or link is never stored, including in `correo_saliente`.
- S8 Sessions: after a password change «Se cierran todas»: previously issued JWTs are rejected; new logins work.
- S9 Screens: «Pedirla en ambas, cambiarla en Web»: Mobile adds «Olvidé mi contraseña»; the emailed link always opens the Web.

## Tasks

- T1 [S1-S4] Outbox table, migration + SQL script, purchase and refund emails, tests, docs — gentle-ai-worker — commit: pending
- T2 [S1-S4] Independent verification of T1 (Risk item 4: concurrency; payment transaction) — gentle-ai-verify — commit: n/a — done
- T3 [S5-S8] API: request and reset endpoints, token storage, JWT invalidation, tests, docs — gentle-ai-worker — commit: pending
- T4 [S5-S9] Web: request and reset pages, tests, docs — gentle-ai-worker — commit: pending
- T5 [S6, S9] Mobile: request screen, tests — gentle-ai-worker — commit: pending
- T6 [S5-S9] Independent verification of T3-T5 (Risk item 2: security) — gentle-ai-verify — commit: n/a

## Log

- L1 (Diego): «esa aplicación es venderla Arruti y bueno tenemos que seguir desarrollándola, porque hay cosas que para agregar a tu correo electrónico que te puedo agregar esto o perfeccionar de lo que tenemos» (dictated; «Arruti» confirmed as a dictation error).
- L2 (Diego, choice): emails = «Compra confirmada con sus pasajes», «Recuperar contraseña», «Aviso de devolución»; provider = «Solo simulado por ahora».
- L3 (Diego, choice): design approved, including the outbox and single-use token, which have no course evidence. The quotes in S1-S7 come from the approved preview.
- L4 (Diego, choice): sessions = «Se cierran todas»; screens = «Pedirla en ambas, cambiarla en Web».
- L5 (2026-12-23 UTC): T1 checks on a disposable MySQL 26.7: MySqlPurchase --run 513 PASS, MySqlAbonos --run 126 PASS, MySqlAdministration --run 116 PASS; PaymentContracts 443; PurchaseHoldSchema 25/25.
- L6: T2 verifier: S1-S4 pass. F1 (vacuous rollback test) and F2 (invalid URL undocumented) fixed; new check observed RED with atomicity broken, then GREEN.
- L7 (parent decisions for T3): recovery emails are not stored in correo_saliente (S7); session invalidation uses a per-user credential version claim; tokens issued before the change count as version 0, so deploying does not close sessions.
