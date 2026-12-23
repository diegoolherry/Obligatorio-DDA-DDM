---
title: 0009 — QR opaco y consumo atómico
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Services/Operational/EmisionCompra.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/FabricaAbonos.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/TicketsService.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/TicketsRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/AbonosValidacionRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/ValidacionesProcesadasRepository.cs
verified: 6422ca7
status: current
---

# 0009. QR opaco y consumo atómico

- **Estado:** accepted
- **Fecha:** 2026-11-29 (idempotencia de abonos; el consumo de tickets es de MVP-005, 2026-11-24)
- **Decisores:** Diego para la idempotencia ([seguimiento de MVP-006](../../../odd/tasks/mvp-006-abonos.md), L18). Las reglas conceptuales integran la base aprobada por Diego y Enzo ([informe §4](../../project-report.md#4-solución-y-decisiones-tecnológicas))
- **Afecta:** tickets, abonos y validación del cobrador

## Contexto

El cobrador valida siempre contra la API. Dos escaneos simultáneos no pueden usar el mismo ticket ni descontar de más, y un reintento tras una respuesta incierta podía descontar dos unidades de un abono.

## Decisión

El QR es un valor aleatorio sin datos personales ni estado. La validación consume el ticket o descuenta una unidad del abono con un único `UPDATE` condicional. El cliente del cobrador genera un `idValidacion` por escaneo y lo reutiliza al reintentar: la API devuelve la respuesta guardada sin repetir el efecto.

## Alternativas consideradas

Las fuentes no registran alternativas.

## Consecuencias

- El saldo no puede quedar negativo y un ticket admite un solo consumo.
- No hay validación sin conexión con la API.
- `idValidacion` es opcional: sin él, un reintento no está protegido ([API](../../reference/api.md)).

## En el código

- [`EmisionCompra.cs`](../../../src/Api/API-Berruti/API-Berruti/Services/Operational/EmisionCompra.cs) y [`FabricaAbonos.cs`](../../../src/Api/API-Berruti/API-Berruti/Services/Operational/FabricaAbonos.cs): `QrOpaco` son 32 bytes de `RandomNumberGenerator` en hexadecimal.
- [`TicketsRepository.cs`](../../../src/Api/API-Berruti/API-Berruti/Repositories/Operational/TicketsRepository.cs): `ConsumirAsync`.
- [`AbonosValidacionRepository.cs`](../../../src/Api/API-Berruti/API-Berruti/Repositories/Operational/AbonosValidacionRepository.cs): `SET a.saldo = a.saldo - 1` condicional.
- [`ValidacionesProcesadasRepository.cs`](../../../src/Api/API-Berruti/API-Berruti/Repositories/Operational/ValidacionesProcesadasRepository.cs): transacción `ReadCommitted` con clave `id_validacion`.
