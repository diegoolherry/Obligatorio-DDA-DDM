---
title: Ubicación de servicios — datos
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Models/Location/**
  - src/Api/API-Berruti/API-Berruti/Data/BerrutiDbContext.cs
  - src/Api/API-Berruti/API-Berruti/Services/Location/**
verified: 6422ca7
status: current
---

# Datos de ubicación

`usuario` se documenta en [cuentas y acceso](../cuentas-y-acceso/data.md); `servicio` en [catálogo](../catalogo/data.md).

```mermaid
erDiagram
    usuario ||--o{ cobrador_servicio : asignado
    servicio ||--o{ cobrador_servicio : cubre
    cobrador_servicio ||--o{ posicion_recibida : publica
```

| Entidad.campo | Tipo | Significado y valores | Escribe |
| --- | --- | --- | --- |
| `cobrador_servicio.usuario_id` | `US-`, PK parcial | Cobrador asignado | `ReinicioLocal` (seed) |
| `cobrador_servicio.servicio_id` | varchar 36, PK parcial | Servicio asignado; cascada al borrar | ídem |
| `posicion_recibida.posicion_id` | GUID texto | Identificador | `UbicacionService.PublicarAsync` |
| `posicion_recibida.usuario_id`, `servicio_id` | FK compuesta a la asignación | Quién y para qué servicio | ídem |
| `posicion_recibida.latitud`, `longitud` | decimal(9,6), grados | ±90 y ±180, hasta 6 decimales | ídem, desde el cliente |
| `posicion_recibida.recibida_utc` | datetime(6) UTC | Reloj del servidor, no del teléfono | ídem |

Índice `ix_posicion_servicio_recibida` (servicio, recibida). Las publicaciones rechazadas no se guardan. La precisión GPS se muestra en el móvil pero no se envía.

Retención: TBD (owner: equipo). No hay purga en el código leído.
