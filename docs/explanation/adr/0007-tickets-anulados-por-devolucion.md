---
title: 0007 — Los tickets de un pago devuelto quedan anulados
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Services/Operational/TicketsService.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/TicketsRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/ConfirmacionesCompraRepository.cs
verified: 6422ca7
status: current
---

# 0007. Los tickets de un pago devuelto quedan anulados

- **Estado:** accepted
- **Fecha:** 2026-11-19
- **Decisores:** Diego, en la revisión cruzada de MVP-004 (FIN-013 en el [backlog](../../tasks.json))
- **Afecta:** tickets, validación y «Mis compras»

## Contexto

Un pago puede terminar `Devuelto` después de emitidos los tickets, por ejemplo con una devolución manual desde el panel TEST de Mercado Pago.

## Decisión

Esos tickets no sirven para viajar. No se borran ni se les escribe un estado: se deriva de ticket → compra → pago. La validación no los consume y el pasajero los ve como anulados.

## Alternativas consideradas

El backlog descarta borrar tickets, para conservar el historial. No registra otras alternativas.

## Consecuencias

- Se conservan ticket, compra y pago.
- `DevolucionPendiente` no anula: solo `Devuelto` ([seguimiento](../../../odd/tasks/fin-013-anular-tickets-devueltos.md), L2, decisión del agente).

## En el código

- [`TicketsRepository.cs`](../../../src/Api/API-Berruti/API-Berruti/Repositories/Operational/TicketsRepository.cs): `TicketsRepository.ConsumirAsync` excluye `p.estado = 'Devuelto'`.
- [`TicketsService.cs`](../../../src/Api/API-Berruti/API-Berruti/Services/Operational/TicketsService.cs): `ResultadoValidacion.AnuladoPorDevolucion` y `EstadoTicket.Anulado`.
- [`ConfirmacionesCompraRepository.cs`](../../../src/Api/API-Berruti/API-Berruti/Repositories/Operational/ConfirmacionesCompraRepository.cs): la conciliación guarda `EstadoPago.Devuelto`.

## Preguntas abiertas

- La anulación depende de que la base conozca la devolución. La Web ofrece «Verificar pago» solo con pago pendiente o desconocido ([`CompraItinerario.razor`](../../../src/Web/Web-App/Web-App/Components/Purchase/CompraItinerario.razor)) y la API no tiene webhooks. ¿Cómo se sincroniza una devolución manual posterior a la compra confirmada? (owner: TBD)
