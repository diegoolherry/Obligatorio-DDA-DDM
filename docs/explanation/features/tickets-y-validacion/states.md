---
title: Tickets y validación — estados
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Services/Operational/TicketsService.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/TicketsRepository.cs
  - src/Api/API-Berruti/API-Berruti/DTOs/Operational/TicketPasajeroDto.cs
  - src/Mobile/src/services/Tickets/**
verified: 6422ca7
status: current
---

# Estados

## Ticket (`EstadoTicket`)

Se deriva en cada lectura (`TicketsService.Mapear`), no se guarda. Prioridad: `Anulado` > `Utilizado` > `Vencido` > `SinUsar`.

```mermaid
stateDiagram-v2
    [*] --> SinUsar : compra confirmada
    SinUsar --> Utilizado : validacion valida
    SinUsar --> Vencido : pasa el dia de salida
    SinUsar --> Anulado : pago devuelto
    Utilizado --> Anulado : pago devuelto
    Vencido --> Anulado : pago devuelto
```

| Estado | Derivado de | Dónde se fija el dato |
|---|---|---|
| `SinUsar` | pago no `Devuelto`, `usado_utc` nulo, día de salida ≥ hoy | alta en `EmisionCompra` |
| `Utilizado` | `usado_utc` con valor | `TicketsRepository.ConsumirAsync` |
| `Vencido` | `Salida.Date < hoy` (Uruguay) | ninguna escritura: avanza el reloj |
| `Anulado` | `pago.estado = Devuelto` | conciliación del pago, ver [compra y pagos](../compra-y-pagos/states.md) |

Guardas del consumo (una sola sentencia `UPDATE`): QR igual, `usado_utc IS NULL`, servicio igual al elegido, `salida` desde el inicio de hoy y pago distinto de `Devuelto`. Antes, el servicio exige que el cobrador esté asignado a ese servicio.

## Resultados de validación (no son estados)

| `ResultadoValidacion` | Condición, en orden de prioridad | Efecto |
|---|---|---|
| `Valido` | el `UPDATE` afectó una fila | consume el ticket |
| `CodigoInexistente` | QR con más de 128 caracteres o no alfanumérico, o sin ticket ni abono | ninguno |
| `AnuladoPorDevolucion` | pago `Devuelto` | ninguno |
| `TramoIncorrecto` | el ticket es de otro servicio | ninguno |
| `YaUtilizado` | `usado_utc` con valor, devuelve esa hora | ninguno |
| `Vencido` | día de salida anterior a hoy | ninguno |

## Hallazgos

1. **Un ticket de un servicio futuro se puede consumir hoy.** La guarda es solo `ti.salida >= inicio de hoy`, sin límite superior (`src/Api/API-Berruti/API-Berruti/Repositories/Operational/TicketsRepository.cs:51`). [mvp.md](../../mvp.md) habla de validar el "tramo actual".
2. **Resuelto (FIN-048-03): la copia offline de Mobile acepta `anulado`.** `TicketsCache` guarda `sinUsar`, `utilizado`, `vencido` y `anulado` y rechaza cualquier otro estado. Sin conexión, el ticket anulado se muestra como «Anulado» y sin QR, igual que con conexión. Antes, una lista con un ticket anulado no se guardaba y quedaba la copia anterior.
3. **Solo `Devuelto` anula.** Un pago en `DevolucionPendiente` deja el ticket utilizable; ver [hallazgos de compra y pagos](../compra-y-pagos/states.md).
4. **Una copia offline no vence sola.** Conserva el estado recibido; la pantalla advierte que puede no estar al día.
