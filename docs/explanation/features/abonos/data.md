---
title: Abonos — datos
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Data/BerrutiDbContext.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/Abono.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/AsignacionAbonos.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/ValidacionProcesadaRegistro.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/FabricaAbonos.cs
verified: 6422ca7
status: current
---

# Datos

Dueña de `asignacion_abonos`, `abono` y `validacion_procesada`. `usuario` y la auditoría administrativa están en [cuentas y acceso](../cuentas-y-acceso/data.md), `parada` en [catálogo](../catalogo/data.md) y `ticket` en [tickets y validación](../tickets-y-validacion/data.md). Fuente del esquema: `BerrutiDbContext`. El modelo conceptual previo está en [data-model.md](../../data-model.md).

```mermaid
erDiagram
    usuario ||--o{ asignacion_abonos : recibe
    asignacion_abonos ||--|{ abono : agrupa
    usuario ||--o{ validacion_procesada : procesa
    asignacion_abonos {
        string asignacion_id PK
        string pasajero_id FK
        string clave_itinerario
        date vigente_desde
        boolean suspendida
        boolean vigente
    }
    abono {
        string abono_id PK
        string asignacion_id FK
        int orden
        int iniciales
        int saldo
        string qr_opaco UK
    }
    validacion_procesada {
        string id_validacion PK
        string cobrador_id FK
        datetime creada_utc
        string respuesta_json
    }
```

No se guarda dinero: `iniciales` y `saldo` son viajes. El código no tiene precio ni cobro de abonos.

## asignacion_abonos

| Campo | Tipo | Significado | Valores válidos | Unidad | Lo escribe |
|---|---|---|---|---|---|
| `asignacion_id` | varchar(36) | Identificador | GUID | — | `FabricaAbonos` |
| `pasajero_id` | varchar(8) | Dueño, nunca sale por HTTP | FK `usuario` | — | `AbonosService` |
| `origen_id`, `destino_id` | varchar(36) | Extremos del itinerario | FK `parada`, distintos | — | `FabricaAbonos` |
| `clave_itinerario` | varchar(120) | Paradas unidas con `\|`, igual para ida y vuelta | menor orden ordinal de ambos sentidos | — | `FabricaAbonos.Clave` |
| `vigente_desde`, `vigente_hasta` | date | Mes calendario completo | `hasta >= desde` | día de Uruguay | `FabricaAbonos` |
| `generacion` | int | 1 más las renovaciones | ≥ 1 | — | `FabricaAbonos` |
| `suspendida` | bool | Suspensión de todo el conjunto | — | — | `EstablecerSuspensionAsync` |
| `vigente` | bool nulo | Conjunto no reemplazado | `1` o nulo | — | `ReemplazarAsync` |
| `creado_utc` | datetime(6) | Alta | — | UTC | `FabricaAbonos` |
| `reemplazada_utc` | datetime(6) nulo | Momento del reemplazo | con valor si y solo si `vigente` es nulo | UTC | `ReemplazarAsync` |

`uq_asignacion_abonos_vigente` (clave, pasajero, `vigente_desde`, `vigente`; `pasajero_id` no lo encabeza y tiene su propio índice, FIN-047) permite a lo sumo un conjunto vigente. MySQL admite repetir nulos, así que conserva el historial.

## abono

| Campo | Tipo | Significado | Valores válidos | Unidad | Lo escribe |
|---|---|---|---|---|---|
| `abono_id` | varchar(36) | Identificador | GUID | — | `FabricaAbonos` |
| `asignacion_id` | varchar(36) | Conjunto | FK | — | `FabricaAbonos` |
| `orden` | int | Posición del tramo | ≥ 1, único por conjunto | — | `FabricaAbonos` |
| `extremo_a_id`, `extremo_b_id` | varchar(36) | Par de paradas, en ambos sentidos | FK `parada`, distintos | — | `FabricaAbonos` |
| `iniciales` | int | Saldo de partida | 1 a 60 (`ck_abono_iniciales`) | viajes | administrador |
| `saldo` | int | Viajes disponibles | `0 <= saldo <= iniciales` (`ck_abono_saldo`) | viajes | alta y `DescontarAsync` |
| `qr_opaco` | varchar(128) ascii_bin | Contenido del QR | 64 hexadecimales aleatorios, único | — | `FabricaAbonos` |

## validacion_procesada

Clave de idempotencia de `POST /api/validaciones-ticket`, para tickets y abonos.

| Campo | Tipo | Significado | Valores válidos | Unidad | Lo escribe |
|---|---|---|---|---|---|
| `id_validacion` | varchar(36) ascii_bin | `idValidacion` del cliente | UUID en minúsculas | — | `ValidacionesProcesadasRepository` |
| `cobrador_id` | varchar(8) | Primer cobrador que la procesó | FK `usuario` | — | ídem |
| `creada_utc` | datetime(6) | Alta, con índice | — | UTC | ídem |
| `respuesta_json` | longtext | Respuesta HTTP serializada, se repite idéntica | JSON | — | ídem |

## Retención

No hay borrado de filas: los conjuntos reemplazados se conservan y `validacion_procesada` no tiene limpieza. Plazo: TBD (owner: TBD).
