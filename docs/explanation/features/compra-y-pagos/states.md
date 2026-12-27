---
title: Compra y pagos — estados
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Models/Operational/EstadoPago.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/IntentosCompraRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/IntentosPendientesRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/PagosRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/ConfirmacionesCompraRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/CancelacionesIntentoRepository.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/PagosService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/ConciliacionesPagoService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/CancelacionesIntentoService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/ReglasInicioPago.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/PoliticaConfirmacionCompra.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/MercadoPagoCheckoutClient.cs
verified: 6422ca7
status: current
---

# Estados

## Pago

`EstadoPago`: `Pendiente`, `Desconocido`, `Aprobado`, `Rechazado`, `DevolucionPendiente`, `Devuelto`. El diagrama muestra las transiciones esperadas; las demás que el código permite están en [Hallazgos](#hallazgos).

```mermaid
stateDiagram-v2
    [*] --> Desconocido : reservar pago
    Desconocido --> Pendiente : orden pendiente
    Desconocido --> Rechazado : fallo previo al envio u orden rechazada
    Pendiente --> Rechazado : rechazada o cancelada
    Pendiente --> Desconocido : estado no reconocido
    Pendiente --> Aprobado : aprobada a tiempo y con lugar
    Desconocido --> Aprobado : aprobada a tiempo y con lugar
    Pendiente --> DevolucionPendiente : aprobada tarde o sin lugar
    Desconocido --> DevolucionPendiente : aprobada tarde o sin lugar
    Pendiente --> Devuelto : el proveedor informa devuelta
    Desconocido --> Devuelto : el proveedor informa devuelta
    Aprobado --> DevolucionPendiente : devolucion parcial informada
    Aprobado --> Devuelto : devolucion informada
    DevolucionPendiente --> Devuelto : devolucion verificada
    Rechazado --> [*]
    Devuelto --> [*]
```

| Desde | Hacia | Disparador y guarda | Código |
| --- | --- | --- | --- |
| — | `Desconocido` | `POST …/pagos` con hold vigente, servicio sin salir, huella coincidente y sin pago no rechazado; bajo lock del intento | `PagosRepository.ReservarAsync` |
| `Desconocido` | `Pendiente` | Orden creada coincidente, sin importe pagado | `RegistrarOrdenAsync` → `ReglasInicioPago.EstadoTrasCrearOrden` |
| `Desconocido`, `Pendiente` | `Rechazado` | La orden recién creada ya viene rechazada, sin importe pagado | ídem |
| `Desconocido` | `Rechazado` | `FalloPreEnvioProveedorException` o `ArgumentException` al crear la orden; sin orden ni importe pagado | `PagosService.IniciarAsync` → `PagosRepository.RechazarSinOrdenAsync` |
| cualquiera | el informado | Sincronización o cancelación, salvo las reglas de `EstadoConciliado`: `Devuelto` no cambia; `DevolucionPendiente` solo pasa a `Devuelto`; `Aprobado` no baja a `Pendiente`, `Desconocido` ni `Rechazado` | `ConfirmacionesCompraRepository.ConciliarAsync` |
| `Pendiente`, `Desconocido` | `Rechazado` | Orden `created` sin pago cancelada en el proveedor: al sincronizar con hold vencido o al cancelar el intento | `ConciliacionesPagoService.CancelarOrdenVencidaSinPagoAsync`, `CancelacionesIntentoService.CerrarPagoAsync`, y luego `ConciliarAsync` |
| (orden aprobada) | `Aprobado` | Importe completo, hora de la API estrictamente menor que `hold_vence_utc` y disponibilidad revalidada: en la misma transacción se crea la compra | `PoliticaConfirmacionCompra.Decidir`, `ConciliarAsync` |
| (orden aprobada) | `DevolucionPendiente` | Sin compra y falla alguna de esas guardas | `MarcarDevolucionPendiente` |
| `Aprobado` | `DevolucionPendiente` | El proveedor informa `partially_refunded` (con o sin compra), o se aprueba un pago cuando la compra es de otro pago | `ConciliarAsync`, `GuardarSeguimientoAsync` |

Traducción del estado del proveedor (`MercadoPagoCheckoutClient.MapearEstado`):

| Orden | `EstadoPago` |
| --- | --- |
| `processed/accredited` con importe completo | `Aprobado` |
| `processed/refunded`, `refunded/refunded` | `Devuelto` |
| `processed/partially_refunded` | `DevolucionPendiente` |
| `created`, `processing` en revisión o proceso, `action_required/waiting_capture` | `Pendiente` |
| `canceled`, `failed` con los detalles listados en el código | `Rechazado` |
| cualquier otra combinación | `Desconocido` |

## Intento de compra y hold

No hay columna de estado: se derivan de `intento_compra.hold_vence_utc`, la fila en `compra` y los pagos del intento.

| Estado derivado | Condición |
| --- | --- |
| Vigente | Sin compra y `hold_vence_utc` > ahora |
| Vencido (incluye cancelado) | Sin compra y `hold_vence_utc` ≤ ahora. No se distingue una cancelación de un vencimiento |
| Confirmado | Existe `compra` con su `intento_id` |
| Requiere atención (`/pendiente`) | Sin compra y con hold vigente o pago `Pendiente`, `Desconocido` o `Aprobado`; o cualquier pago `DevolucionPendiente` (`IntentosPendientesRepository.BuscarIdPendienteAsync`) |

```mermaid
stateDiagram-v2
    [*] --> Vigente : crear intento
    Vigente --> Vencido : pasa el plazo
    Vigente --> Vencido : cancelar sin pago vivo
    Vigente --> Confirmado : pago aprobado a tiempo y con lugar
    Confirmado --> [*]
    Vencido --> [*]
```

| Transición | Guarda | Código |
| --- | --- | --- |
| Alta | Pasajero activo, itinerario ofrecido y asientos libres bajo lock de `salida` | `IntentosCompraRepository.CrearAsync` |
| Vencimiento | Ninguna escritura; cada consulta compara con la hora actual | `ReglasInicioPago.HoldVigente` y consultas de ocupación |
| Cancelación | Sin compra; todos los pagos `Devuelto`, o `Rechazado` sin importe pagado; bajo lock del intento | `CancelacionesIntentoRepository.ExpirarHoldAsync` |
| Confirmación | Ver la fila de `Aprobado` | `ConciliarAsync` |

Un hold vencido nunca se renueva. Un asiento está ocupado si hay un hold vigente o un ticket emitido con intervalo superpuesto (`DisponibilidadAsientos.Ocupados`, `OcupacionAsientosCompra.TicketsConfirmados`).

Un lugar parado y el cupo de un viaje sin asientos numerados (FIN-048) se ocupan y liberan igual: cuentan con ticket emitido o con la reserva vigente.

## Hallazgos

Las rutas son relativas a `src/Api/API-Berruti/API-Berruti/`. Surgen de leer el código; no se reprodujeron en ejecución.

1. **`Rechazado` no es terminal en la conciliación.** `EstadoConciliado` acepta cualquier estado informado desde `Rechazado` (`Repositories/Operational/ConfirmacionesCompraRepository.cs:333-338`): puede volver a `Pendiente` o `Desconocido`, o pasar a `Aprobado`.
2. **Un pago rechazado anterior no se vuelve a consultar.** Sincronizar y cancelar toman solo el pago más reciente (`ConfirmacionesCompraRepository.cs:305-308`). Si tras un reintento se aprueba la orden anterior, el código no lo detecta ni la devuelve.
3. **El resultado depende del cliente.** No hay webhook ni tarea en segundo plano. Si el pasajero paga y no vuelve a sincronizar, el pago queda `Pendiente`, sin compra ni devolución. [El modelo](../../data-model.md#acuerdo-conceptual-de-compra-hold-y-reintentos) pide seguir la devolución hasta su confirmación.
4. **`Desconocido` sin salida.** Si la orden nunca se creó, la búsqueda devuelve vacío (`Services/Operational/ConciliacionesPagoService.cs:59-60`) y la cancelación responde `502` (`Services/Operational/CancelacionesIntentoService.cs:119`). El intento no puede iniciar otro pago ni cancelarse, y sigue en `/pendiente` salvo que haya uno más nuevo. El hold igual vence.
5. **Una devolución no libera el asiento.** La ocupación cuenta todos los tickets, sin mirar el estado del pago (`Repositories/Operational/OcupacionAsientosCompra.cs:8-27`), aunque el ticket figure `Anulado` (`Services/Operational/TicketsService.cs:237`).
6. **Devolución parcial con compra.** El pago queda `DevolucionPendiente` sin `clave_devolucion`, la compra y los tickets siguen vigentes y no se pide devolución (`ConfirmacionesCompraRepository.cs:102-119`). Sin compra, en cambio, se pide la devolución completa.
7. **Pasajero inactivo responde `500` en parte de la API.** `UnauthorizedAccessException` (`Repositories/Operational/IntentosCompraRepository.cs:304`) no se captura en `IntentosCompraController`, `CotizacionesCompraController` ni `PagosController`; `ConciliacionesPagoController` responde `404` y otros controllers `401`.

## Preguntas abiertas

- TBD (owner: TBD): ¿los hallazgos 1 a 6 son comportamiento aceptado o trabajo pendiente?
