---
title: Compra y pagos — flujos
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Services/Operational/IntentosCompraService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/CotizacionesCompraService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/PagosService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/ConciliacionesPagoService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/CancelacionesIntentoService.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/IntentosCompraRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/PagosRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/ConfirmacionesCompraRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/CancelacionesIntentoRepository.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/MercadoPagoCheckoutClient.cs
  - src/Web/Web-App/Web-App/Components/Purchase/CompraItinerario.razor
  - src/Mobile/src/components/Purchase/PurchaseFlow.tsx
verified: 6422ca7
status: current
---

# Flujos

Todas las transacciones de estos flujos son `READ COMMITTED`. Ninguna queda abierta durante una llamada a Mercado Pago. `Cliente` es Web o Mobile.

| Transacción | Locks `SELECT ... FOR UPDATE`, en orden |
| --- | --- |
| Crear intento | `salida` de cada tramo con asiento (orden ordinal); luego contador `IC-` |
| Reservar pago | `intento_compra`; luego contador `PG-` |
| Registrar orden, rechazar sin orden | `intento_compra` |
| Conciliar y confirmar | `intento_compra`, `salida` (orden ordinal); luego contadores `CO-`, `CS-`, `TI-` |
| Vencer el hold al cancelar | `intento_compra` |

## Compra exitosa: reserva

```mermaid
sequenceDiagram
    autonumber
    participant C as Cliente
    participant API
    participant DB as MySQL
    C->>API: GET /api/itinerarios
    API-->>C: itinerarios ofrecidos
    C->>API: GET /api/servicios/{id}/asientos
    API-->>C: disponibilidad, no reserva
    C->>API: POST /api/intentos-compra con claveCreacion
    API->>DB: BEGIN y lock de salida
    API->>DB: buscar la clave y revalidar servicios y asientos
    alt clave ya usada con la misma selección
        API-->>C: 200 intento guardado
    else asiento ocupado
        API->>DB: ROLLBACK
        API-->>C: 409
    else reserva válida
        API->>DB: insertar intento, tramos y holds, COMMIT
        API-->>C: 201 con holdVenceEn
    end
    C->>API: GET .../cotizacion
    API-->>C: precio vigente y huella
```

Si la respuesta de la creación se pierde, el cliente repite la misma solicitud con la misma clave. Dos creaciones simultáneas con la misma clave se resuelven por el índice único.

**Sin asientos (FIN-048).** Si ningún asiento cubre un tramo y queda lugar parado, la creación responde `409 requiereViajarParado`; el cliente avisa y reenvía con `aceptaParados: true`. La confirmación vuelve a comprobar el límite ([API](../../../reference/api.md#lugares-parados-fin-048)).

En Web (FIN-048-02):

- La búsqueda muestra «Completo», sin botón de compra, si un tramo llega con `disponibilidad: completo`; con `soloParados` avisa que se viaja parado antes de empezar.
- Antes de reservar, el aviso «Te toca ir parado» con su casilla de aceptación solo aparece sin una solicitud previa cuando la búsqueda dijo `soloParados` y el plano del tramo no tiene asientos libres. Si el plano está lleno sin ese dato, solo dice que no quedan asientos (el máximo puede ser 0) y la creación va sin `aceptaParados`: ante `409 requiereViajarParado` muestra el aviso con los tramos; ante otro 409 informa que no quedan lugares.
- La aceptación vale para esa compra, se borra al recargar la disponibilidad y la reserva siguiente usa otra `claveCreacion`. El reintento de un resultado ambiguo repite clave y aceptación. Si tras elegir un asiento liberado hay un 409 común y el plano vuelve a estar lleno, el aviso vuelve sin marcar.
- Como la aceptación cubre toda la compra, el intento o la cotización pueden traer parado un tramo que el aviso no nombró: antes de «Acepto el precio y continuar» se lo nombra y se pide aceptarlo (la compra se puede cancelar). Antes de iniciar un pago nuevo en una compra retomada se pide la aceptación de todos los tramos parados, también los aceptados antes y también si el pago anterior terminó rechazado; verificar un pago iniciado o abrir su checkout no pide nada. Cerrar y reabrir la compra desmarca la casilla.
- Con otro tramo lleno que el aviso no nombra, la creación va sin `aceptaParados` para que la API nombre los tramos. Si un 409 común llega con un tramo lleno y un asiento elegido en otro, el mensaje agrega qué tramo no tiene asientos, sin afirmar que no quedan lugares.
- El aviso toma el foco una vez al aparecer. Los tramos del `409 requiereViajarParado` se leen con los límites de Mobile (cuerpo de hasta 8192 caracteres, 10 tramos sin orden repetido, nombres de hasta 200); fuera de ellos es un 409 común.
- El resumen, la confirmación, la compra retomada y «Mis compras» dicen «Va parado» en lugar del asiento. Si al reservar se liberó un asiento, lo avisa y el número figura en el ticket.

## Compra exitosa: pago y confirmación

```mermaid
sequenceDiagram
    autonumber
    participant C as Cliente
    participant API
    participant DB as MySQL
    participant MP as Mercado Pago
    C->>API: POST .../pagos con la huella
    API->>DB: tx con lock del intento, insertar pago Desconocido y tramos, COMMIT
    API->>MP: GET /users/me y POST /v1/orders (X-Idempotency-Key)
    MP-->>API: orden created y checkout_url
    API->>DB: tx con lock del intento, guardar orden y estado Pendiente
    API-->>C: 200 con checkoutUrl
    C->>MP: paga en Checkout Pro
    C->>API: POST .../pagos/sincronizar
    API->>MP: GET /v1/orders/{id}
    MP-->>API: processed/accredited
    API->>DB: tx con locks de intento y salidas
    API->>DB: revalidar disponibilidad y plazo
    API->>DB: SAVEPOINT antes_contadores_compra y pedir contadores
    API->>DB: revalidar otra vez, insertar compra, servicios y tickets, COMMIT
    API-->>C: 200 con pago Aprobado, compra y tickets
```

- Si ya hay un pago no rechazado, `POST .../pagos` lo devuelve sin crear otra orden.
- Si la huella no coincide, responde `409` con la cotización actual y el pasajero vuelve a aceptar.
- Si la compra ya existe, sincronizar la devuelve sin duplicar tickets.
- Un servicio que ya salió (hora de Uruguay) no se reserva, no se cotiza ni inicia un pago (FIN-047, [detalle](../../../reference/api.md#intentos-de-compra-corte-http)). Sincronizar, confirmar, devolver y cancelar no cambian.
- Ante ese rechazo, Web y Mobile avisan que el servicio ya salió y ofrecen buscar otro viaje; no ofrecen reintentar la creación, el precio ni el pago, ni abrir el checkout. Con un intento existente se puede cancelar y, si el rechazo fue al iniciar el pago o al cancelar, verificar el pago.
- Un pago pendiente de un viaje que ya salió no entrega su checkout: la API responde `checkoutUrl: null` con `servicioSalido: true`, y Web y Mobile avisan, dejan cancelar o verificar y no ofrecen abrir el checkout ni reintentar. Un checkout ya abierto en otra pestaña todavía se puede pagar; ese pago aprobado se procesa como siempre.

## Resultado incierto del proveedor y reconciliación

```mermaid
sequenceDiagram
    autonumber
    participant C as Cliente
    participant API
    participant DB as MySQL
    participant MP as Mercado Pago
    C->>API: POST .../pagos
    API->>DB: insertar pago Desconocido, COMMIT
    API->>MP: POST /v1/orders
    Note over API,MP: timeout, error de red o respuesta ilegible
    API-->>C: 202 pago Desconocido
    C->>API: POST .../pagos/sincronizar
    alt sin id de orden
        API->>MP: buscar por external_reference desde creado_utc menos 5 min
    else con id de orden
        API->>MP: GET /v1/orders/{id}
    end
    alt fallo o búsqueda vacía
        API-->>C: se devuelve el pago guardado sin cambios
    else orden única y coincidente
        API->>DB: conciliar bajo locks
        API-->>C: 200, o 202 si sigue Desconocido
    end
```

Un fallo anterior al envío (datos inválidos o verificación TEST) no es incierto: el pago queda `Rechazado`, la API responde `500` y se puede reintentar dentro del hold. No hay reintentos automáticos en la API. Ver [hallazgos 3 y 4](states.md#hallazgos).

## Aprobación tardía o sin lugar: devolución

```mermaid
sequenceDiagram
    autonumber
    participant C as Cliente
    participant API
    participant DB as MySQL
    participant MP as Mercado Pago
    C->>API: POST .../pagos/sincronizar
    API->>MP: leer orden
    MP-->>API: aprobada
    API->>DB: bajo locks, hold vencido o asiento tomado
    API->>DB: DevolucionPendiente y clave_devolucion, COMMIT
    API->>MP: POST /v1/orders/{id}/refund (X-Idempotency-Key)
    alt pedido aceptado
        API->>MP: GET /v1/orders/{id}
        API->>DB: conciliar, Devuelto si lo informa
    else fallo
        Note over API: queda DevolucionPendiente
    end
    API-->>C: estado del pago, sin compra ni tickets
    C->>API: sincronizar de nuevo mientras siga pendiente
    API->>MP: repite el pedido con la misma clave
```

Si el savepoint ya pidió contadores y la segunda validación falla, se vuelve a `antes_contadores_compra` y se confirma solo el cambio del pago.

## Cancelación concurrente con la confirmación

```mermaid
sequenceDiagram
    autonumber
    participant C as Cliente
    participant Canc as Cancelacion
    participant Conf as Sincronizacion
    participant DB as MySQL
    participant MP as Mercado Pago
    C->>Canc: POST .../cancelacion
    Canc->>MP: leer orden del pago Pendiente o Desconocido
    alt no verificable
        Canc-->>C: 502, el hold se mantiene
    else con importe pagado o en proceso
        Canc-->>C: 409
    else created sin pago
        Canc->>MP: cancelar con clave UUID v5
        Canc->>DB: conciliar como Rechazado
    end
    Note over Canc,Conf: el lock de intento_compra serializa las dos transacciones
    alt confirma primero
        Conf->>DB: inserta la compra, COMMIT
        Canc->>DB: lock, ve la compra
        Canc-->>C: 409
    else cancela primero
        Canc->>DB: lock, sin compra ni pago vivo, vence el hold, COMMIT
        Conf->>DB: lock, relee el plazo vencido
        Conf->>DB: una aprobación pasa a DevolucionPendiente
        Canc-->>C: 204
    end
```

- El lock no cubre las llamadas al proveedor: por eso `ExpirarHoldAsync` revalida compra y pagos.
- Un pago nuevo creado mientras se cancelaba da `409`; si llega después, `ReservarAsync` encuentra el hold vencido.
- Repetir la cancelación de un intento ya vencido y sin pago vivo responde `204`.
- Si el proveedor canceló pero la conciliación local falló, el pago sigue `Pendiente` hasta otra sincronización ([contrato](../../../reference/api.md#intentos-de-compra-corte-http)).
