---
title: 0006 — Hold de 15 minutos para el asiento
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Services/Operational/ParametrosCompra.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/IntentosCompraRepository.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/ReglasInicioPago.cs
  - src/Api/API-Berruti/API-Berruti/appsettings.json
verified: 6422ca7
status: current
---

# 0006. Hold de 15 minutos para el asiento

- **Estado:** accepted
- **Fecha:** 2026-11-19
- **Decisores:** Diego y Enzo ([acuerdo en el modelo](../data-model.md#acuerdo-conceptual-de-compra-hold-y-reintentos))
- **Afecta:** compra y disponibilidad de asientos

## Contexto

Mientras el pasajero paga, el asiento no puede venderse a otra persona. La base conceptual conjunta previa definía cinco minutos.

## Decisión

El hold dura 15 minutos configurables desde que la API lo crea. Recargar, volver a cotizar o reintentar no lo reinicia.

## Alternativas consideradas

| Opción | Por qué no |
| --- | --- |
| Cinco minutos (base conceptual previa) | Reemplazada por la decisión conjunta; las fuentes no registran el motivo. |

## Consecuencias

- Una aprobación posterior al vencimiento no confirma ni emite, y requiere devolución.
- Un pago pendiente o desconocido sigue bloqueando otro intento de pago aunque el hold haya vencido.

## En el código

- [`appsettings.json`](../../../src/Api/API-Berruti/API-Berruti/appsettings.json): `Compra:HoldMinutos` = 15; [`ParametrosCompra.cs`](../../../src/Api/API-Berruti/API-Berruti/Services/Operational/ParametrosCompra.cs) exige un entero positivo.
- [`IntentosCompraRepository.cs`](../../../src/Api/API-Berruti/API-Berruti/Repositories/Operational/IntentosCompraRepository.cs) fija `HoldVenceUtc` al crear el intento.
- [`ReglasInicioPago.cs`](../../../src/Api/API-Berruti/API-Berruti/Services/Operational/ReglasInicioPago.cs): `ReglasInicioPago.HoldVigente`.
