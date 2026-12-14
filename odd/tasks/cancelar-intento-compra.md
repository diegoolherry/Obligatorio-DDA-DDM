# Cancelar un intento de compra desde Blazor

Feature: el pasajero puede cancelar una compra en curso para no esperar el hold de 15 minutos.
Branch: `feat/fin-cancelar-intento` (desde `origin/main` 9c881cf). Backlog: FIN-040.

## Specs

- S1. "deberiamos agregar un boton en blazor para cancelar una compra cuando se inicia, porque al comprar se tiene q esperar el hold de 15 minutos para hacer otra."
- S2. Alcance (decisión del usuario): "También con pago iniciado sin aprobar". Si hay una orden de Mercado Pago pendiente, se cancela en el proveedor y el pago queda Rechazado. Si la orden ya tiene un monto pagado o está Aprobada, se rechaza la cancelación.
- S3. UX (decisión del usuario): "Confirmar y volver a la búsqueda". Un diálogo de confirmación; al aceptar se libera el asiento, se cierra el panel y se puede elegir otro itinerario de inmediato.
- S4. Backlog (decisión del usuario): "Tarea FIN nueva + rama desde main". Tarea nueva en `docs/tasks.json` con criterios de aceptación, en su propia rama con PR para revisión cruzada.
- S6. Contrato compartido (Enzo hará el mismo botón en mobile): `POST /api/intentos-compra/{intentoId}/cancelacion`, rol Pasajero, sin cuerpo. Respuestas: 204 cancelado (idempotente: un hold ya vencido sin pago vivo también da 204); 409 con mensaje de texto si hay compra, pago Aprobado/DevolucionPendiente, monto pagado, orden en proceso o un pago vivo detectado bajo el lock; 502 con mensaje si Mercado Pago no confirmó la cancelación (hold y pago sin cambios, se puede reintentar); 404 intento inexistente o ajeno; 401 sin identidad o pasajero inactivo; 400 id vacío; 500 genérico.
- S5. Invariantes (AGENTS.md): pruebas automáticas obligatorias para pagos y concurrencia; la cancelación se serializa con la conciliación/confirmación tomando el lock `intento_compra` y nunca libera el hold de un intento con compra, pago Aprobado, DevolucionPendiente o monto pagado.

## Tasks

- T1 [S4] Registrar FIN-040 en `docs/tasks.json` — inline — commit: 0009ad8
- T2 [S2,S5] API `POST /api/intentos-compra/{intentoId}/cancelacion` + pruebas de contrato de pagos (PaymentContracts) — inline — commit: 6c7bb92
- T2b [S5,S6] Prueba MySQL de concurrencia/invariantes de `CancelacionesIntentoRepository` + `docs/reference/api.md` — worker — commit: 7b5e78e, 5b13f39, c3758be, a0428f6 (MySQL ejecutado: PASS)
- T3 [S1,S3] Blazor: `CompraCliente.CancelarIntentoAsync` + botón con confirmación en `CompraItinerario.razor` + pruebas WebPurchase — worker — commit: 46565d4
- T4 [S1-S5] Verificación independiente (Risk: pagos, concurrencia) — gentle-ai-verify — commit: n/a

## Log

- L1 (usuario): "deberiamos agregar un boton en blazor para cancelar una compra cuando se inicia, porque al comprar se tiene q esperar el hold de 15 minutos para hacer otra. Si tenes alguna duda decime"
- L2 (exploración): el bloqueo de una segunda compra está en `BuscarItinerario.razor` (`/pendiente` + `SeleccionarCompra`), no en la API. `IntentoCompra` no tiene estado: vigencia = `HoldVenceUtc > ahora`. No existe endpoint de cancelación; `data-model.md:242` lo deja abierto.
- L3 (usuario, decisiones): alcance = también con pago iniciado sin aprobar; UX = confirmar y volver a la búsqueda; backlog = tarea FIN nueva + rama desde main.
- L4 (decisión técnica): cancelar = adelantar `HoldVenceUtc` a "ahora" dentro de una transacción con `SELECT ... FOR UPDATE` sobre `intento_compra`; sin migración. Orden de MP pendiente: se cancela con `ClaveCancelacion` y se concilia como Rechazado antes de liberar el hold; si no se puede verificar, se rechaza la cancelación (502).
- L5 (usuario): "enzo tmb va a hacer lo mismo pero en mobile" → el endpoint es contrato compartido (S6).
- L6 (evidencia T2): implementado `CancelacionesIntentoController`, `CancelacionesIntentoService`, `CancelacionesIntentoRepository` (lock `SELECT ... FOR UPDATE` sobre `intento_compra`, rechaza con compra o cualquier pago no Rechazado/Devuelto, `ExecuteUpdateAsync` de `HoldVenceUtc` a ahora o `CreadoUtc`+1µs por `ck_intento_compra_plazo`). RED: compilación fallida por tipos inexistentes; GREEN: `dotnet run --project tests/PaymentContracts/PaymentContracts.csproj` → `Checks: 430; failures: 0`.
- L7 (verificación 1, 6c7bb92): S2/S6 PASS, S5 parcial. Corregidos en 5594ed0: mismatch al conciliar → 502; Rechazado con monto pagado cuenta como vivo. PaymentContracts 432/432.
- L8 (verificación 2): S1/S2/S3/S6 PASS; S4/S5 parcial (MySQL sin ejecutar). WebPurchase 300/300, builds OK. Hallazgos bajos: falta test MySQL de Rechazado con monto pagado y de serialización con confirmación (compra), pista «Verificar pago» cuando el botón no está visible, docs sin 502 por ClaveCreacion vacía. Se acepta el catch amplio de InvalidOperationException (falla cerrada: 502 sin liberar hold).
- L9 (usuario, 2026-12-13T20:26-03:00): "MySQL purchase integration checks passed. Test rows and occupied seats were intentionally retained. Todo pass." — MySqlPurchase --prepare/--run sobre berruticomprastests recreada vacía.
- L10 (decisión): FIN-039 ya existe en la rama `fix/fin-039-hora-hold` (hora del hold en hora de Uruguay, creada antes). Esta tarea se renumera a FIN-040. Esa rama también toca `CompraItinerario.razor` (`MostrarFecha`): posible conflicto menor al integrar.
- L11 (recorrido manual con ego-browser, 2026-12-13 ~20:45 -03:00, API y Web locales de esta rama, pasajero nuevo creado por el agente): IC-3 sin pago → confirmación en línea → panel cerrado, sin aviso de compra en curso, 15 viajes y nuevo intento IC-4 creado enseguida. IC-4 con pago Pendiente en MP TEST → cancelar: GET orden 200 y POST /v1/orders/{id}/cancel 200, panel cerrado. Con el pasajero previo, IC-1 (hold vencido, pago Pendiente) dio 502 correcto: MP responde 404 a su orden guardada (creada con otras credenciales); queda trabado también para /pagos/sincronizar: desfase de datos local preexistente, fuera de alcance. Capturas: D:/CTC/Semestre-4/ego-fin040/ (fuera del repo).
- L12 (2026-12-13): antes de publicar se detectó que main ya tiene #233 (Enzo, d528d44) con el mismo endpoint `POST /api/intentos-compra/{intentoId}/cancelacion` en IntentosCompraController + Mobile. Mergear esta rama duplicaría la ruta. Diego decide hablarlo con Enzo; la rama queda sin push hasta decidir qué API queda (la de Enzo con solo la Web de esta rama, o reemplazarla por esta).
- L13 (2026-12-13): publicadas #234 (borrador, implementación completa para comparar) y la PR Web-only sobre main con la API de #233 (rama feat/fin-040-web-cancelar, commits 505d3cb y 46185ab; WebPurchase 302/302, build Web OK). Pendiente: recorrido contra la API de #233 y decisión de Diego/Enzo.
- L14 (2026-12-13): main sumó #232 (hora del hold) y #236 (FIN-040 = eliminar parada). La PR Web #235 se integró con merge de origin/main (sin reescribir historia; el force-push fue bloqueado) y se renumeró a FIN-041: WebPurchase 305/305, build Web OK, check validate pass, MERGEABLE. #234 queda en borrador con conflictos a propósito hasta decidir la API.
