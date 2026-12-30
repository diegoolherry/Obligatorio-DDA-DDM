---
title: Tickets y validación
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/TicketsController.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/ValidacionesTicketController.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/TicketsService.cs
  - src/Web/Web-App/Web-App/Components/Counter/TicketsVenta.razor
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/TicketsRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/ValidacionesProcesadasRepository.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/Ticket*.cs
  - src/Api/API-Berruti/API-Berruti/DTOs/Operational/ValidacionTicketDto.cs
  - src/Api/API-Berruti/API-Berruti/DTOs/Operational/TicketPasajeroDto.cs
  - src/Mobile/src/components/Tickets/**
  - src/Mobile/src/components/TicketValidation/**
  - src/Mobile/src/services/Tickets/**
  - src/Mobile/src/services/TicketValidation/**
verified: 6422ca7
status: current
---

# Tickets y validación

- El pasajero consulta sus tickets (uno por tramo comprado) y muestra el QR de cada uno. En Mobile, también desde una copia local sin conexión.
- El cobrador elige un servicio asignado, escanea un QR y la API decide el resultado. El mismo endpoint acepta [abonos](../abonos/README.md).

La emisión de tickets pertenece a [compra y pagos](../compra-y-pagos/README.md), también la de una venta de mostrador (FIN-045-02): esos tickets se validan igual y no aparecen en la cuenta de ningún pasajero. Los contratos HTTP están en [api.md](../../../reference/api.md).

El ticket de mostrador se imprime desde el navegador (`TicketsVenta.razor`, FIN-045-03): uno por tramo, con recorrido, fecha y hora, asiento o «Va parado», importe, agencia, identificadores, el QR con el código opaco y la leyenda «No es un comprobante fiscal». No lleva nombre ni contacto. Los estilos de impresión de `app.css` dejan solo los tickets, con 72 mm de ancho para rollo de 80 mm o A4, sin partir un ticket entre páginas. El vendedor de la agencia y la administración lo reimprimen por número de venta, con el mismo QR.

## Componentes (C4 nivel 3)

```mermaid
flowchart TB
    subgraph mobile["App Mobile"]
        my["MyTickets"]
        cache["TicketsCache"]
        scan["TicketValidationScreen"]
        flow["TicketValidationFlow"]
    end
    subgraph api["API"]
        tc["TicketsController"]
        vc["ValidacionesTicketController"]
        svc["TicketsService"]
        repo["TicketsRepository"]
        proc["ValidacionesProcesadasRepository"]
        abo["AbonosValidacionRepository"]
    end
    db[("MySQL")]
    my --> cache
    my --> tc
    scan --> flow --> vc
    tc --> svc
    vc --> svc
    svc --> repo --> db
    svc --> proc --> db
    svc --> abo --> db
```

| Componente | Responsabilidad | Código |
|---|---|---|
| `TicketsController` | `GET /api/tickets`, rol `Pasajero`, dueño tomado del token | [TicketsController.cs](../../../../src/Api/API-Berruti/API-Berruti/Controllers/Operational/TicketsController.cs) |
| `ValidacionesTicketController` | `POST /api/validaciones-ticket`, rol `Cobrador` | [ValidacionesTicketController.cs](../../../../src/Api/API-Berruti/API-Berruti/Controllers/Operational/ValidacionesTicketController.cs) |
| `TicketsService` | Estado del ticket, decisión de validación, idempotencia | [TicketsService.cs](../../../../src/Api/API-Berruti/API-Berruti/Services/Operational/TicketsService.cs) |
| `TicketsRepository` | Consultas y `UPDATE` condicional de consumo | [TicketsRepository.cs](../../../../src/Api/API-Berruti/API-Berruti/Repositories/Operational/TicketsRepository.cs) |
| `ValidacionesProcesadasRepository` | Transacción por `idValidacion` | [ValidacionesProcesadasRepository.cs](../../../../src/Api/API-Berruti/API-Berruti/Repositories/Operational/ValidacionesProcesadasRepository.cs) |
| `MyTickets`, `TicketDetail`, `TicketsCache` | Lista, detalle con QR y copia local | `src/Mobile/src/components/Tickets/`, `src/Mobile/src/services/Tickets/` |
| `TicketValidationScreen`, `TicketValidationFlow` | Cámara, máquina de estados del escaneo y reintento | `src/Mobile/src/components/TicketValidation/`, `src/Mobile/src/services/TicketValidation/` |

En Web, los tickets se ven dentro de `MisCompras.razor`, documentada en [compra y pagos](../compra-y-pagos/README.md). Un ticket parado dice «Va parado» en lugar del asiento (FIN-048-02).

## Depende de / lo usan

- Usa: [compra y pagos](../compra-y-pagos/data.md) (`compra_servicio`, tramo comprado, `pago`), [catálogo](../catalogo/data.md) (`servicio`), [cuentas y acceso](../cuentas-y-acceso/data.md) (usuario, rol), asignación cobrador–servicio y [abonos](../abonos/data.md).
- Lo usan: el listado de compras (`ComprasService` reutiliza `TicketsService.Mapear`).
- Externo: la cámara del teléfono (`expo-camera`) y `AsyncStorage` para la copia local.

## Ver también

[Datos](data.md) · [Estados](states.md) · [Flujos](flows.md) · [Offline-first en Mobile](../../offline-first-mobile.md)

## Preguntas abiertas

- TBD (owner: TBD): ¿se puede validar un ticket de un servicio de un día futuro? El código lo permite (ver [hallazgos](states.md#hallazgos)).
- TBD (owner: TBD): retención de `ticket`.
