---
title: Abonos — estados
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Services/Operational/EstadosAbono.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/AbonosService.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/AbonosRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/AbonosValidacionRepository.cs
verified: 6422ca7
status: current
---

# Estados

## Abono (`EstadoAbono`)

No se guarda: lo deriva `EstadosAbono.Calcular`. Prioridad: `Vencido` > `Suspendido` > `Agotado` > `Activo`.

```mermaid
stateDiagram-v2
    [*] --> Activo : asignar o renovar
    Activo --> Agotado : descuento del ultimo viaje
    Activo --> Suspendido : suspender
    Agotado --> Suspendido : suspender
    Suspendido --> Activo : reactivar con saldo
    Suspendido --> Agotado : reactivar sin saldo
    Activo --> Vencido : termina el mes
    Agotado --> Vencido : termina el mes
    Suspendido --> Vencido : termina el mes
```

| Estado | Derivado de | Dónde se fija el dato |
|---|---|---|
| `Activo` | dentro o antes del mes, no suspendido, `saldo > 0` | `FabricaAbonos.Construir` |
| `Agotado` | `saldo <= 0` | `AbonosValidacionRepository.DescontarAsync` |
| `Suspendido` | `asignacion_abonos.suspendida` | `AbonosRepository.EstablecerSuspensionAsync` |
| `Vencido` | hoy (Uruguay) posterior a `vigente_hasta` | ninguna escritura |

Un abono de un mes futuro figura `Activo`, pero sin QR (`motivoQrOculto`) y la validación responde `NoVigente`.

## Conjunto de abonos

Vigente o reemplazado, guardado en `vigente` y `reemplazada_utc`.

```mermaid
stateDiagram-v2
    [*] --> Vigente : asignar
    Vigente --> Reemplazado : renovar, si no esta suspendido
    Reemplazado --> [*]
```

| Transición | Guarda | Código |
|---|---|---|
| alta | pasajero activo, itinerario ofrecido en el mes, mes actual o futuro, 1 a 60 viajes, sin duplicado | `AbonosService.AsignarAsync`, `CrearAsync` |
| renovar | conjunto vigente y no suspendido, mismo itinerario, mes actual o futuro | `RenovarAsync`, `ReemplazarAsync` |
| suspender o reactivar | conjunto vigente, repetir es idempotente | `SuspenderAsync`, `ReactivarAsync` |

Un conjunto reemplazado no aparece en los listados y la validación lo informa `Vencido`.

## Hallazgos

1. **La renovación anula el saldo actual de inmediato, aunque el mes nuevo sea futuro** (`src/Api/API-Berruti/API-Berruti/Services/Operational/AbonosService.cs:95`). La Web propone por defecto el mes siguiente (`src/Web/Web-App/Web-App/Components/Pages/Admin/AdministracionAbonos.razor:313`), lo que deja al pasajero sin abono válido hasta que empiece. La pérdida del saldo está documentada (L5) en [api.md](../../../reference/api.md). Falta confirmar si incluye este caso.
2. **Se puede renovar hacia un mes anterior al del conjunto**, mientras no sea pasado. Por ejemplo, reemplazar un conjunto futuro por uno del mes en curso.
3. **Se puede suspender o reactivar un conjunto de un mes terminado** (`AbonosService.cs:158`). No cambia el estado mostrado, que sigue `Vencido`, pero sí escribe auditoría.
