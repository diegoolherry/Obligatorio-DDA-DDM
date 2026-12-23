---
title: Asistente de viajes — modelo de datos
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Models/Assistant/**
  - src/Api/API-Berruti/API-Berruti/Data/BerrutiDbContext.cs
  - src/Api/API-Berruti/API-Berruti/Services/Assistant/AsistenteService.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Assistant/**
verified: 6422ca7
status: current
---

# Modelo de datos

```mermaid
erDiagram
    mensaje_asistente {
        long mensaje_id PK
        guid conversacion_id
        string pasajero_id
        string rol
        text contenido
        datetime fecha_utc
    }
```

No hay tabla de conversaciones ni FK a `usuario`: `pasajero_id` guarda el identificador público ([cuentas y acceso](../cuentas-y-acceso/data.md)). Índice `ix_mensaje_asistente_conversacion` (`conversacion_id`, `mensaje_id`).

## Diccionario de datos

| Campo | Tipo | Significado | Valores válidos | Quién lo escribe |
|---|---|---|---|---|
| `mensaje_id` | bigint autoincremental | Orden de la conversación | — | MySQL |
| `conversacion_id` | guid | Conversación | Distinto de vacío. Lo genera el cliente | `AsistenteService.EnviarAsync` |
| `pasajero_id` | ascii(43) | Dueño | Claim `sub` del token | Igual |
| `rol` | string(10) | Autor | `pasajero`, `asistente` (sin `CHECK`) | Igual |
| `contenido` | text utf8mb4 | Pregunta recortada o respuesta ya depurada (sin marcas, códigos ni Markdown) | Pregunta de 2 a 1000 caracteres | Igual |
| `fecha_utc` | datetime(6) | Momento de la pregunta, igual para el par | UTC | Igual |

Las sugerencias (`SugerenciaViajeDto`, con su `PrecioTotal`) no se guardan. Los importes solo pueden quedar como texto dentro de `contenido`. El cálculo de precios pertenece a [compra y pagos](../compra-y-pagos/README.md).

## Retención

TBD (owner: equipo). El repositorio no tiene operaciones de borrado y el contenido se guarda como texto sin cifrado propio de la aplicación.
