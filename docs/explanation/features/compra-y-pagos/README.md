---
title: Compra y pagos — visión general
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/ItinerariosController.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/CotizacionesCompraController.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/IntentosCompraController.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/IntentosPendientesController.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/CancelacionesIntentoController.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/AsientosServicioController.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/PagosController.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/ConciliacionesPagoController.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/ComprasController.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/ItinerariosService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/CotizacionesCompraService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/IntentosCompraService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/IntentosPendientesService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/CancelacionesIntentoService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/AsientosServicioService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/PagosService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/ConciliacionesPagoService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/ComprasService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/MercadoPagoCheckoutClient.cs
  - src/Web/Web-App/Web-App/Components/Purchase/**
  - src/Web/Web-App/Web-App/Services/Purchase/**
  - src/Web/Web-App/Web-App/Components/Counter/**
  - src/Web/Web-App/Web-App/Services/Operational/MostradorCliente.cs
  - src/Web/Web-App/Web-App/Services/Operational/VentasEnCurso.cs
  - src/Mobile/src/components/Purchase/**
  - src/Mobile/src/services/Purchase/**
verified: 6422ca7
status: current
---

# Compra y pagos

El pasajero busca un itinerario, reserva (con asiento si el servicio lo tiene), acepta el precio, paga en Checkout Pro TEST de Mercado Pago y recibe una compra con un ticket por tramo. También puede retomar o cancelar un intento y ver sus compras.

| Caso de uso | Acceso | Entrada |
| --- | --- | --- |
| Buscar itinerarios y ver asientos de un servicio | Anónimo | `ItinerariosController`, `AsientosServicioController` |
| Crear, consultar y cotizar un intento | Rol `Pasajero` | `IntentosCompraController`, `CotizacionesCompraController` |
| Retomar el intento pendiente | Rol `Pasajero` | `IntentosPendientesController` |
| Iniciar, consultar y sincronizar el pago | Rol `Pasajero` | `PagosController`, `ConciliacionesPagoController` |
| Cancelar el intento | Rol `Pasajero` | `CancelacionesIntentoController` |
| Listar las compras propias | Rol `Pasajero` | `ComprasController` |
| Vender en efectivo en la agencia | Rol `Vendedor` | `VentasMostradorController` ([contrato](../../../reference/api.md#venta-en-efectivo-fin-045-02)) |

Los contratos HTTP están en la [referencia de la API](../../../reference/api.md#intentos-de-compra-corte-http). Los conceptos de concurrencia e idempotencia se explican en [la guía de defensa de MVP-004](../../mvp-004-defensa-conceptos.md).

## Componentes (C4 nivel 3)

```mermaid
flowchart TB
    web["Web: BuscarItinerario, CompraItinerario, CompraCliente"]
    movil["Mobile: PurchaseFlow, PurchaseService"]
    subgraph api["Contenedor API"]
        ctrl["Controllers/Operational"]
        busq["ItinerariosService"]
        intento["IntentosCompra, Cotizaciones, Pendientes, Asientos"]
        pago["PagosService"]
        conc["ConciliacionesPagoService"]
        canc["CancelacionesIntentoService"]
        repoI["IntentosCompraRepository"]
        repoP["PagosRepository"]
        repoC["ConfirmacionesCompraRepository"]
        repoX["CancelacionesIntentoRepository"]
        gw["MercadoPagoCheckoutClient"]
    end
    db[("MySQL")]
    mp["Mercado Pago (externo)"]
    web --> ctrl
    movil --> ctrl
    ctrl --> busq
    ctrl --> intento
    ctrl --> pago
    ctrl --> conc
    ctrl --> canc
    intento --> repoI
    intento --> busq
    pago --> repoP
    pago --> gw
    conc --> repoC
    conc --> gw
    canc --> repoC
    canc --> repoX
    canc --> gw
    repoI --> db
    repoP --> db
    repoC --> db
    repoX --> db
    gw -->|"HTTPS"| mp
```

`ComprasService`, `ComprasPasajeroRepository`, `AsientosServicioRepository`, `IntentosPendientesRepository` y `BusquedaItinerariosRepository` son lecturas; se omiten del diagrama.

| Componente | Responsabilidad | Código (bajo `src/Api/API-Berruti/API-Berruti/`) |
| --- | --- | --- |
| `ItinerariosService` | Combina servicios directos y con un transbordo, con la tarifa vigente | `Services/Operational/ItinerariosService.cs` |
| `IntentosCompraRepository` | Crea intento, tramos y holds bajo lock de la salida | `Repositories/Operational/IntentosCompraRepository.cs` |
| `CotizacionesCompraService` | Recotiza y calcula la huella SHA-256 | `Services/Operational/CotizacionesCompraService.cs` |
| `PagosService`, `PagosRepository` | Reserva el pago antes de llamar al proveedor | `Services/Operational/PagosService.cs` |
| `ConciliacionesPagoService` | Lee la orden, concilia, cancela órdenes vencidas y pide devoluciones | `Services/Operational/ConciliacionesPagoService.cs` |
| `ConfirmacionesCompraRepository` | Aplica el resultado y emite compra y tickets en una transacción | `Repositories/Operational/ConfirmacionesCompraRepository.cs` |
| `PoliticaConfirmacionCompra`, `EmisionCompra` | Decide confirmar o devolver; arma compra, servicios y tickets | `Services/Operational/` |
| `CancelacionesIntentoService` | Cierra el pago en el proveedor y vence el hold | `Services/Operational/CancelacionesIntentoService.cs` |
| `MercadoPagoCheckoutClient` | Verifica la cuenta TEST; crea, lee, busca, cancela y devuelve órdenes | `Services/Operational/MercadoPagoCheckoutClient.cs` |

## Dependencias

- Usa: [catálogo](../catalogo/data.md) (servicio, salida, tarifa, vehículo y asientos) y [cuentas y acceso](../cuentas-y-acceso/data.md) (usuario y rol).
- La usan: [tickets y validación](../tickets-y-validacion/data.md), que es dueña de `ticket`. La reasignación de vehículo (`SalidasRepository.ReasignarVehiculoAsync`) lee holds y tickets vendidos.
- Externo: Mercado Pago (`/v1/orders` y `/users/me`), con timeout de 20 s por solicitud (`MercadoPagoCheckoutClient.RequestTimeout`).
- Configuración: `Compra:HoldMinutos` (15 en `appsettings.json`) y las claves `MercadoPago:*` leídas por `ParametrosMercadoPago.Desde`.

No hay webhook ni tarea en segundo plano: el resultado del pago avanza solo cuando un cliente llama a `sincronizar` o `cancelacion`.

## Clientes

- Web (`CompraItinerario.razor`) y Mobile (`PurchaseFlow.tsx`) repiten una creación ambigua con la misma `claveCreacion` y solo abren una `checkoutUrl` HTTPS.
- Ante un `202` de `sincronizar`, Web lee el cuerpo (`CompraCliente.SincronizarPagoAsync`) y Mobile lo descarta y muestra resultado desconocido (`PurchaseService.syncPayment`).
- Web muestra «Completo», pide aceptar antes de reservar un lugar parado y rotula «Va parado» ([flujos](flows.md#compra-exitosa-reserva), FIN-048-02).
- El mostrador Web (`/mostrador`, `VentaMostrador.razor`, FIN-045-03) reutiliza la búsqueda, el plano de asientos y el cliente de disponibilidad de la compra. Genera una `claveVenta` por envío y, si no llega respuesta, repite exactamente el mismo cuerpo; la venta pendiente queda solo en la memoria del circuito, así que recargar la pierde. Con lugares parados aceptados manda `numeroAsiento` en cada tramo sentado, para que la API no deje parado un tramo que el vendedor no avisó. La guía de uso es [vender en el mostrador](../../../how-to/vender-en-el-mostrador.md).
- Lugares parados en Mobile (FIN-048): la búsqueda muestra «Completo» (sin botón de compra) o «No quedan asientos: se viaja parado». Si la búsqueda dijo `soloParados` o la API respondió `409 requiereViajarParado`, `PurchaseFlow` nombra cada tramo parado y pide aceptarlo antes de reservar; sin aceptación no envía `aceptaParados`. Con un plano lleno que la búsqueda no anunció solo dice «No quedan asientos en este tramo.» y deja iniciar la compra sin aceptación, porque el máximo puede ser 0: la API decide, y ante el otro `409` avisa que no quedan lugares. La aceptación vale solo para esos tramos y esa compra, y una nueva aceptación crea otra `claveCreacion`. La compra muestra «Va parado» en lugar del asiento. Antes de iniciar un pago nuevo se pide la aceptación de cada tramo parado que no se haya aceptado en ese flujo, también en un intento retomado, con o sin un pago anterior rechazado. Verificar un pago ya iniciado o abrir su checkout no la pide. Un `409` que obliga a volver a elegir asiento descarta la aceptación y avisa además qué tramos no tienen asientos; un tramo que la API había nombrado parado deja de anunciarse si el plano recargado muestra un asiento libre. Mientras no hay reserva, quien no quiere viajar parado puede usar «Volver a los resultados». `AuthenticationService` solo expone de ese `409` los tramos validados, nunca el texto del servidor.
- La lista de compras está en Web (`MisCompras.razor`, `MisComprasCliente`). No se encontró consumo de `GET /api/compras` en `src/Mobile/src`.

## Ver también

[Datos](data.md) · [Estados y hallazgos](states.md) · [Flujos](flows.md)

## Preguntas abiertas

- TBD (owner: TBD): ¿quién debe conciliar los pagos de un pasajero que no vuelve a la aplicación?
- TBD (owner: TBD): ¿cómo se cierra un pago `Desconocido` cuya orden no existe en el proveedor?
- TBD (owner: TBD): ¿un ticket anulado por devolución debe liberar el asiento?
- TBD (owner: TBD): ¿hay un corte de venta antes de la salida? [El modelo](../../data-model.md#acuerdo-conceptual-de-compra-hold-y-reintentos) lo deja abierto.
- TBD (owner: TBD): retención de intentos, holds y pagos; el código revisado no los borra.
