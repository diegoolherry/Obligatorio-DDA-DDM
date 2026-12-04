# FIN-003: disponibilidad por intervalo y confirmación concurrente de compra

Owner Diego, reviewer Enzo. Branch `feature/fin-003-disponibilidad` from `origin/main` (281627a, FIN-002 API merged in PR #147; Web PR #148 open). Own PR, API only.
MVP-004 already implements holds by interval, the salida `FOR UPDATE` lock, `a<d && c<b`, the 15-minute hold and the late-approval policy (explorer map, L3). High-risk: migration (item 1) and concurrent seat sale (item 4) → independent verification.

## Specs

- **S1 Política previa.** Backlog criterion: «Antes de implementar el ciclo, decisión explícita y revisión cruzada definen duración, inicio y liberación del hold y política de pago TEST pendiente, rechazado y aprobado/verificado tarde; sin valores predeterminados inventados.» Backlog evidence: «hold de 15 minutos configurables desde creación en API (decisión de Diego y Enzo, confirmada en la revisión cruzada del 2026-11-19), sin reinicio; rechazo definitivo reintenta con tiempo restante; pendiente/desconocido bloquea otro pago hasta resolución autoritativa aun vencido el hold; aprobación posterior al vencimiento no confirma ni emite y sigue devolución.» FIN-017 L2 (Diego): «Mantener la política actual de MVP-004». No new policy values are introduced.
- **S2 Intervalo.** Backlog criterion: «El servidor valida extremos de la misma ruta/salida con embarque menor que desembarque y aplica superposición a<d && c<b; pruebas cubren adyacencia, inclusión, separación, intervalos inválidos y salidas distintas.»
- **S3 Concurrencia e idempotencia.** Backlog criterion: «Pruebas concurrentes impiden doble venta superpuesta; solicitudes repetidas o respuesta perdida no duplican compra ni tickets y confirmación revalida configuración e inventario.»
- **S4 Pago TEST.** Backlog criterion: «Solo aprobación TEST verificada por API permite emisión según política acordada; no hay cobros reales, credenciales de producción ni almacenamiento de tarjetas/CVV.»
- **S5 Consulta de asientos (Diego, 2026-12-04, «Consulta + elegir asiento (recomendado)»).** «GET de asientos libres/ocupados del tramo y número de asiento opcional en POST /api/intentos-compra, validado en servidor bajo el lock; sin número, sigue la asignación automática.» Preview approved: `GET /api/servicios/{id}/asientos → [{ numero: 1, disponible: true }, ...]`. Parent design: `[AllowAnonymous]` like `api/itinerarios`; 200 `AsientosServicioDto { servicioId, salidaId, asientos: [{ numero, disponible }] }` ordered by numero; a seat is unavailable when a non-expired hold (`HoldVenceUtc > now`) or a confirmed ticket of the same salida overlaps the service interval; unknown service → 404; service without seat plan (`SinAsiento`, no salida/orders, or no `AsientoSalida` rows) → 409 «El servicio no tiene un plano de asientos.». Read-only; never a reservation.
- **S6 Elegir asiento (same decision).** Preview approved: `POST /api/intentos-compra { ..., numeroAsiento?: 7 } → 409 si el 7 está ocupado en un intervalo superpuesto`. Parent design: optional `NumeroAsiento` per `SeleccionTramoCompraDto` (`Range(1, int.MaxValue)`, independent per tramo for transfers); with `SinAsiento` → 400 «El servicio {id} no admite elegir asiento.»; seat not in the salida plan or overlapping an active hold, a confirmed ticket or another tramo of the same request → 409 «El asiento {n} no está disponible para el tramo seleccionado.»; checked after the salida lock, same transaction as today.
- **S7 Clave de creación (Diego, 2026-12-04, «Clave de creación del cliente (recomendado)»).** «El cliente manda un GUID; repetirlo devuelve el mismo intento. Es el mismo patrón que ya usan los pagos (ClaveCreacion). Requiere una migración aditiva (columna + índice único).» Parent design: optional `ClaveCreacion` (Guid) in the request; nullable `clave_creacion char(36)` on `intento_compra` with unique index (`usuario_id`, `clave_creacion`); same passenger + same key + same tramos (and seats) → 200 with the stored intent, no new hold; same key with a different selection → 409 «La clave de creación ya se usó con otro itinerario.»; a concurrent duplicate insert resolves to the stored intent. Without a key the current behavior stays (201, new intent). Clients adopt it in FIN-004 / a later Mobile task.

## Tasks

| ID | Specs | Route | Commit |
|---|---|---|---|
| T1 Backlog in_progress, this document, reconcile stale purchase docs (data-model §2) | S1 | inline | |
| T2 `GET api/servicios/{servicioId}/asientos` + tests | S2, S5 | inline | |
| T3 Optional `NumeroAsiento` in `POST api/intentos-compra` + tests (invalid intervals, distinct salidas) | S2, S6 | inline, verify (item 4) | |
| T4 Idempotent creation with `ClaveCreacion`: model, migration + SQL, tests | S3, S7 | inline, verify (items 1, 4) | |
| T5 MySQL race suite: same seat overlapping vs adjacent, chosen seat, repeated key | S3, S6, S7 | inline; Diego runs `--mysql` | |
| T6 Docs (api.md, data-model), S4 evidence, PR manual walkthrough | S1-S7 | inline | |

## Log

- **L1** (2026-12-04, Diego): «Acabo de cerrar FIN-002, con que puedo seguir? @docs/tasks.json» → recommendation FIN-003 → «si.»
- **L2** (2026-12-04, Diego): seats «Consulta + elegir asiento (recomendado)»; lost response «Clave de creación del cliente (recomendado)».
- **L3** Explorer map (mx8ynkc0-1-5fur): overlap in `IntentosCompraRepository.IntervalsOverlap` and `OcupacionAsientosCompra`; `ValidarParadasServicioAsync` checks embarque<desembarque on the same salida; `PoliticaConfirmacionCompra` integrated; `Compra:HoldMinutos 15`; Mercado Pago TEST Orders with `processed/accredited` + full amount; no public seat query; each POST creates a new intent; no MySQL race of two intents on the same seat with overlapping intervals; data-model §2 text says policy/idempotency not implemented (stale).
