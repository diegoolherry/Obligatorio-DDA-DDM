---
title: 0003 — Pagos con Mercado Pago (Orders API) solo en TEST
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Services/Operational/*MercadoPago*.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/ConciliacionesPagoService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/PagosService.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/ConfirmacionesCompraRepository.cs
verified: 6422ca7
status: current
---

# 0003. Pagos con Mercado Pago (Orders API) solo en TEST

- **Estado:** accepted
- **Fecha:** 2026-11-16 (aprobación de Checkout Pro TEST, commit `a206858`)
- **Decisores:** «el usuario», según el [seguimiento de MVP-004](../../../odd/tasks/mvp-004-attempt-hold.md); la fuente no lo nombra
- **Afecta:** compra y pagos (API, Web, Mobile)

## Contexto

El proyecto es académico: no hay cobros reales ni se piden ni guardan datos de tarjeta. El pago se trató primero como una propuesta determinista local y se sustituyó por la integración con Mercado Pago TEST ([seguimiento del modelo](../../../odd/tasks/data-model-design.md)).

## Decisión

Checkout Pro por la Orders API, solo con credenciales TEST. La API crea la orden, devuelve el link y verifica el resultado con el proveedor antes de confirmar la compra y emitir tickets; nunca confía en el éxito que informa el cliente. Antes de cada checkout vuelve a cotizar y el pasajero acepta cualquier cambio de precio.

## Alternativas consideradas

| Opción | Por qué no |
| --- | --- |
| Pago determinista local | Sustituido por la integración con Mercado Pago TEST; la fuente no registra el motivo. |

## Consecuencias

- El resultado puede quedar `Desconocido`: bloquea otro pago hasta resolverlo consultando al proveedor ([política](../data-model.md#acuerdo-conceptual-de-compra-hold-y-reintentos)).
- El pago TEST exige un comprador de prueba y depende del proveedor ([guía](../../how-to/purchase-test-checks.md)).

> Inferido: sin webhooks en la API, un cambio en Mercado Pago se conoce solo cuando un cliente pide sincronizar.

## En el código

- [`MercadoPagoCheckoutClient.cs`](../../../src/Api/API-Berruti/API-Berruti/Services/Operational/MercadoPagoCheckoutClient.cs): `CrearOrdenAsync` usa `https://api.mercadopago.com/v1/orders`; una respuesta con `live_mode` distinto de `false` se rechaza.
- [`ConciliacionesPagoService.cs`](../../../src/Api/API-Berruti/API-Berruti/Services/Operational/ConciliacionesPagoService.cs): `ConciliacionesPagoService.SincronizarAsync`.

## Preguntas abiertas

- [MVP §3.2](../mvp.md) todavía la describe como «no una integración implementada», y el código y el informe la muestran implementada. ¿Se actualiza ese texto? (owner: TBD)
