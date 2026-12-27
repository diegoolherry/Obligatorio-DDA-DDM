---
title: Tickets y validación — datos
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Data/BerrutiDbContext.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/Ticket.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/EmisionCompra.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/TicketsRepository.cs
verified: 6422ca7
status: current
---

# Datos

Esta feature es dueña de `ticket`. `validacion_procesada`, compartida por tickets y abonos, se documenta en [abonos](../abonos/data.md#validacion_procesada). `compra_servicio`, `tramo_intento_compra` y `pago` están en [compra y pagos](../compra-y-pagos/data.md), `servicio` en [catálogo](../catalogo/data.md) y `usuario` en [cuentas y acceso](../cuentas-y-acceso/data.md).

```mermaid
erDiagram
    compra_servicio ||--o| ticket : emite
    usuario |o--o{ ticket : valida
    ticket {
        string ticket_id PK
        string compra_servicio_id FK
        string qr_opaco UK
        datetime emitido_utc
        datetime usado_utc
        string validado_por_usuario_id FK
    }
```

## Diccionario

Fuente: `BerrutiDbContext` (mapeo de `Ticket`).

| Campo | Tipo | Significado | Valores válidos | Unidad | Lo escribe |
|---|---|---|---|---|---|
| `ticket_id` | varchar(8) ascii | Identificador | prefijo `TI-` (`ck_ticket_id`) | — | emisión de la compra |
| `compra_servicio_id` | varchar(8) | Tramo comprado | FK, único (`uq_ticket_compra_servicio`) | — | `EmisionCompra` |
| `qr_opaco` | varchar(128) ascii_bin | Único contenido del QR | 64 hexadecimales aleatorios, único | — | `EmisionCompra` |
| `emitido_utc` | datetime(6) | Confirmación de la compra | — | UTC | `EmisionCompra` |
| `usado_utc` | datetime(6) nulo | Primer y único uso | nulo = sin usar | UTC | `TicketsRepository.ConsumirAsync` |
| `validado_por_usuario_id` | varchar(8) nulo | Cobrador que validó | nulo si y solo si `usado_utc` es nulo (`ck_ticket_uso`) | — | `TicketsRepository.ConsumirAsync` |

El ticket no guarda estado, importe ni datos del viaje: el estado se deriva (ver [estados](states.md)), el tramo y horarios salen de `tramo_intento_compra` y el importe de `compra_servicio`. `Salida` y `Llegada` son hora local de Uruguay; "hoy" se calcula con la zona de la sección de configuración `Ubicacion`.

Un ticket parado (FIN-048) se reconoce por `tramo_intento_compra.parado`; la API agrega `parado: true` al ticket y a la validación. Un APK anterior descarta el campo antes de guardar la caché y muestra el ticket sin número de asiento.

## Copia local en Mobile

`TicketsCache` guarda en `AsyncStorage`, clave `berrutti:passenger-tickets:v1`, un único registro: `schemaVersion`, `subject` (identificador público), `updatedAt` y la lista de tickets, incluido `qrOpaco`.

En Mobile (FIN-048), la caché acepta el campo opcional `parado` y sigue leyendo las copias guardadas por la versión anterior, que no lo traen; la versión del esquema no cambia. El detalle del ticket muestra «Va parado» en lugar del asiento, también sin conexión.

## Retención

TBD (owner: TBD).
