# Cancelar un intento de compra desde Blazor

Feature: el pasajero puede cancelar una compra en curso para no esperar el hold de 15 minutos.
Branch: `feat/fin-cancelar-intento` (desde `origin/main` 9c881cf). Backlog: FIN-039.

## Specs

- S1. "deberiamos agregar un boton en blazor para cancelar una compra cuando se inicia, porque al comprar se tiene q esperar el hold de 15 minutos para hacer otra."
- S2. Alcance (decisión del usuario): "También con pago iniciado sin aprobar". Si hay una orden de Mercado Pago pendiente, se cancela en el proveedor y el pago queda Rechazado. Si la orden ya tiene un monto pagado o está Aprobada, se rechaza la cancelación.
- S3. UX (decisión del usuario): "Confirmar y volver a la búsqueda". Un diálogo de confirmación; al aceptar se libera el asiento, se cierra el panel y se puede elegir otro itinerario de inmediato.
- S4. Backlog (decisión del usuario): "Tarea FIN nueva + rama desde main". Tarea nueva en `docs/tasks.json` con criterios de aceptación, en su propia rama con PR para revisión cruzada.
- S5. Invariantes (AGENTS.md): pruebas automáticas obligatorias para pagos y concurrencia; la cancelación se serializa con la conciliación/confirmación tomando el lock `intento_compra` y nunca libera el hold de un intento con compra, pago Aprobado, DevolucionPendiente o monto pagado.

## Tasks

- T1 [S4] Registrar FIN-039 en `docs/tasks.json` — inline — commit: pending
- T2 [S2,S5] API `POST /api/intentos-compra/{intentoId}/cancelacion` + pruebas de pagos/concurrencia + `docs/reference/api.md` — inline — commit: pending
- T3 [S1,S3] Blazor: `CompraCliente.CancelarIntentoAsync` + botón con confirmación en `CompraItinerario.razor` + pruebas WebPurchase — inline — commit: pending
- T4 [S1-S5] Verificación independiente (Risk: pagos, concurrencia) — gentle-ai-verify — commit: n/a

## Log

- L1 (usuario): "deberiamos agregar un boton en blazor para cancelar una compra cuando se inicia, porque al comprar se tiene q esperar el hold de 15 minutos para hacer otra. Si tenes alguna duda decime"
- L2 (exploración): el bloqueo de una segunda compra está en `BuscarItinerario.razor` (`/pendiente` + `SeleccionarCompra`), no en la API. `IntentoCompra` no tiene estado: vigencia = `HoldVenceUtc > ahora`. No existe endpoint de cancelación; `data-model.md:242` lo deja abierto.
- L3 (usuario, decisiones): alcance = también con pago iniciado sin aprobar; UX = confirmar y volver a la búsqueda; backlog = tarea FIN nueva + rama desde main.
- L4 (decisión técnica): cancelar = adelantar `HoldVenceUtc` a "ahora" dentro de una transacción con `SELECT ... FOR UPDATE` sobre `intento_compra`; sin migración. Orden de MP pendiente: se cancela con `ClaveCancelacion` y se concilia como Rechazado antes de liberar el hold; si no se puede verificar, se rechaza la cancelación (409).
