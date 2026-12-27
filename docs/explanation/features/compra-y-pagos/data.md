---
title: Compra y pagos — datos
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Data/BerrutiDbContext.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/IntentoCompra.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/TramoIntentoCompra.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/HoldAsiento.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/Pago.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/TramoPago.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/Compra.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/CompraServicio.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/EstadoPago.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/IntentosCompraRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/PagosRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/ConfirmacionesCompraRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/CancelacionesIntentoRepository.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/EmisionCompra.cs
verified: 6422ca7
status: current
---

# Datos de compra y pagos

Tablas propias: `intento_compra`, `tramo_intento_compra`, `hold_asiento`, `pago`, `tramo_pago`, `compra` y `compra_servicio` (`BerrutiDbContext.ConfigurarIntentosCompra` y `ConfigurarPersistenciaPago`). El SQL versionado está en `scripts/database/`.

`ticket` se documenta en [tickets y validación](../tickets-y-validacion/data.md); `servicio`, `salida`, tarifa, vehículo y asientos en [catálogo](../catalogo/data.md); `usuario` en [cuentas y acceso](../cuentas-y-acceso/data.md).

```mermaid
erDiagram
    usuario ||--o{ intento_compra : crea
    intento_compra ||--|{ tramo_intento_compra : congela
    tramo_intento_compra ||--o| hold_asiento : retiene
    intento_compra ||--o{ pago : intenta
    pago ||--|{ tramo_pago : fija_precio
    tramo_intento_compra ||--o{ tramo_pago : cotiza
    intento_compra ||--o| compra : confirma
    pago ||--o| compra : paga
    compra ||--|{ compra_servicio : detalla
    tramo_pago ||--o| compra_servicio : origina
    compra_servicio ||--o| ticket : emite
    intento_compra {
        string intento_id PK
        string usuario_id FK
        string clave_creacion UK
        datetime hold_vence_utc
    }
    pago {
        string pago_id PK
        string intento_id FK
        string estado
        decimal importe_esperado
        string clave_creacion UK
    }
    compra {
        string compra_id PK
        string intento_id UK
        string pago_id UK
        decimal importe_total
    }
```

Todas las FK usan `DeleteBehavior.Restrict`. Los ids `IC-`, `PG-`, `CO-`, `CS-` y `TI-` salen de `IContadoresRepository.IncrementarAsync`.

## Diccionario

Las fechas `*_utc` son `datetime(6)` en UTC. `salida` y `llegada` son la hora local del servicio, copiada del catálogo.

### `intento_compra`

| Campo | Tipo | Significado y valores | Lo escribe |
| --- | --- | --- | --- |
| `intento_id` | `varchar(8)`, PK | `IC-n` | `IntentosCompraRepository.CrearAsync` |
| `usuario_id` | `varchar(8)`, FK, opcional | Pasajero activo tomado del token; `NULL` solo en `canal` `Mostrador` | ídem |
| `canal` | `varchar(16)` | `Web` (por defecto) o `Mostrador` (`ck_intento_compra_canal`) | ídem, `VentasMostradorRepository` |
| `creado_utc` | `datetime(6)` | Alta, truncada a microsegundos | ídem |
| `hold_vence_utc` | `datetime(6)` | Fin de la reserva, mayor que `creado_utc` (`ck_intento_compra_plazo`). Alta: `creado_utc` + `Compra:HoldMinutos` | `CrearAsync`; lo adelanta `CancelacionesIntentoRepository.ExpirarHoldAsync` |
| `clave_creacion` | `char(36)`, opcional | GUID del cliente, único por usuario (`uq_intento_compra_usuario_clave`: `clave_creacion`, `usuario_id`) | `CrearAsync` |

No hay columna de estado: ver [estados derivados](states.md#intento-de-compra-y-hold).

### `tramo_intento_compra` (PK `intento_id`, `orden`)

| Campo | Tipo | Significado y valores | Lo escribe |
| --- | --- | --- | --- |
| `orden` | entero ≥ 1 | Posición del tramo | `CrearAsync` (todo el registro; no se actualiza) |
| `servicio_id`, `tramo_id` | `varchar(36)` | Servicio y tramo elegidos | ídem |
| `origen_id`, `origen_nombre`, `destino_id`, `destino_nombre` | `varchar` | Copia de las paradas | ídem |
| `salida`, `llegada` | `datetime(6)` | Horario copiado; `llegada > salida` | ídem |
| `importe` | `decimal(18,2)`, UYU | Precio al reservar, ≥ 0 | ídem |
| `politica_asiento` | texto | `SinAsiento` o `AsignacionAutomatica` | ídem |
| `numero_asiento`, `salida_id`, `orden_embarque`, `orden_desembarque` | enteros y `varchar(8)` | Sentado: los cuatro presentes; sin asiento numerado: los cuatro nulos; parado: solo el número nulo. Embarque < desembarque | ídem |
| `parado` | bool | Lugar parado (FIN-048) | ídem |
| `limite_reservado` | entero nulo | Máximo de parados o capacidad vigente al reservar; nulo en sentados y filas anteriores | ídem |

`intento_compra.acepta_parados` guarda la aceptación de la compra completa.

### `hold_asiento` (PK `intento_id`, `orden`)

| Campo | Tipo | Significado y valores | Lo escribe |
| --- | --- | --- | --- |
| `salida_id`, `numero_asiento` | `varchar(8)`, entero ≥ 1 | Asiento del inventario de la salida | `CrearAsync` |
| `orden_embarque`, `orden_desembarque` | enteros | Intervalo `[embarque, desembarque)` | ídem |

La vigencia sale de `intento_compra.hold_vence_utc`. Las filas no se actualizan ni se borran en los flujos de compra.

### `pago`

| Campo | Tipo | Significado y valores | Lo escribe |
| --- | --- | --- | --- |
| `pago_id` | `varchar(8)`, PK | `PG-n` | `PagosRepository.ReservarAsync` |
| `intento_id` | `varchar(8)`, FK | Varios pagos por intento | ídem |
| `importe_esperado` | `decimal(10,2)` | Total aceptado, > 0 | ídem |
| `importe_pagado` | `decimal(10,2)` | 0 a `importe_esperado`; solo sube con una orden `Aprobado` | `ConfirmacionesCompraRepository.ConciliarAsync` |
| `moneda` | `varchar(3)` | Solo `UYU` | `ReservarAsync` |
| `estado` | texto | Ver [estados](states.md#pago) | `PagosRepository`, `ConciliarAsync` |
| `clave_creacion` | `char(36)`, único | Idempotencia de la orden y `external_reference` (`Pago.ReferenciaExterna`) | `ReservarAsync` |
| `clave_devolucion` | `char(36)`, único | Idempotencia de la devolución; se crea una vez | `MarcarDevolucionPendiente` |
| `orden_proveedor_id` | `varchar(256)`, único | Id de la orden | `RegistrarOrdenAsync`, `ConciliarAsync` |
| `checkout_url` | `varchar(2048)` | URL de Checkout Pro | ídem |
| `creado_utc`, `actualizado_utc` | `datetime(6)` | Alta y último cambio | `PagosRepository`, `ConciliarAsync` |
| `ultima_verificacion_utc` | `datetime(6)`, opcional | Última conciliación | `ConciliarAsync`, `MarcarDevolucionPendiente` |
| `devolucion_solicitada_utc` | `datetime(6)`, opcional | Primera vez que se marcó para devolver (no prueba que el proveedor haya recibido el pedido) | `MarcarDevolucionPendiente` |
| `devolucion_confirmada_utc` | `datetime(6)`, opcional | Primera lectura `Devuelto` | `ConciliarAsync` |

### `tramo_pago` (PK `pago_id`, `orden`)

| Campo | Tipo | Significado y valores | Lo escribe |
| --- | --- | --- | --- |
| `intento_id` | `varchar(8)` | FK compuesta a `pago` y al tramo del intento | `ReservarAsync` |
| `importe` | `decimal(10,2)`, UYU | Precio aceptado del tramo, ≥ 0 | ídem |

### `compra`

| Campo | Tipo | Significado y valores | Lo escribe |
| --- | --- | --- | --- |
| `compra_id` | `varchar(8)`, PK | `CO-n` | `EmisionCompra.Preparar`, guardada por `ConciliarAsync` |
| `intento_id` | único (`uq_compra_intento`) | Una compra por intento | ídem |
| `pago_id` | único (`uq_compra_pago`) | Pago que la originó | ídem |
| `importe_total` | `decimal(10,2)`, UYU | Suma de `tramo_pago`, > 0 | ídem |
| `confirmado_utc` | `datetime(6)` | Hora de la API, anterior a `hold_vence_utc` | ídem |

### `compra_servicio`

| Campo | Tipo | Significado y valores | Lo escribe |
| --- | --- | --- | --- |
| `compra_servicio_id` | `varchar(8)`, PK | `CS-n` | `EmisionCompra.Preparar` |
| `compra_id`, `intento_id`, `pago_id` | FK compuesta a `compra` | Coherencia compra, intento y pago | ídem |
| `orden` | entero ≥ 1, único por compra | FK a `tramo_pago` (`pago_id`, `orden`) | ídem |
| `importe` | `decimal(10,2)`, UYU | Copiado de `tramo_pago` | ídem |

## Venta de mostrador

`VentasMostradorRepository` escribe las mismas tablas con `canal` `Mostrador`, sin `hold_asiento`, más `venta_mostrador` ([modelo](../../data-model.md#venta-de-mostrador-fin-045-02)). Emite con `EmisionCompra.PrepararEfectivo`; `Preparar` sigue exigiendo la orden de Mercado Pago y el hold vigente. Comparte con la Web el bloqueo de `salida`, la revalidación y la asignación de asientos (`ISeleccionCompra`).

## Reglas de dinero

- Moneda única `UYU` (`ck_pago_moneda`, `ValidarOrden`).
- Precisión de 2 decimales. No se redondea: `CotizacionesCompraService.TienePrecisionMonetariaValida` y `ReglasInicioPago.ValidarImportes` rechazan un importe que cambiaría al redondear a 2 decimales (`MidpointRounding.ToEven`).
- Máximo por importe al reservar un pago: 99.999.999,99 (`ReglasInicioPago.ImporteMaximo`); el total debe ser > 0 y la suma de los tramos.
- El cliente no envía importes, solo la huella de la cotización. La huella y la orden usan formato `F2` con cultura invariante.
- El precio se fija en `tramo_pago` al reservar el pago; la confirmación no vuelve a consultar tarifas.
- La orden lleva un único ítem por el total (`CrearOrdenAsync`).
- Devolución: solo completa (`SolicitarDevolucionCompletaAsync`).

## Retención

TBD (owner: TBD).

## Preguntas abiertas

- TBD (owner: TBD): ¿cuánto tiempo se conservan intentos, holds vencidos y pagos?
