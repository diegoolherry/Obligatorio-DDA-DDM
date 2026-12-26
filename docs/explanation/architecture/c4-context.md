---
title: Contexto del sistema (C4 nivel 1)
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Program.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/**
  - src/Api/API-Berruti/API-Berruti/Services/Operational/MercadoPagoCheckoutClient.cs
  - src/Api/API-Berruti/API-Berruti/Services/Assistant/**
  - src/Web/Web-App/Web-App/Components/Pages/**
  - src/Web/Web-App/Web-App/Components/Ui/Mapa*.razor
  - src/Mobile/src/navigation/visibleTabs.ts
  - src/Mobile/src/components/Location/ServiceMap.tsx
  - src/Mobile/eas.json
verified: 6422ca7
status: current
---

# Contexto del sistema

Berruti es una demostración académica para buscar viajes de ómnibus, comprar pasajes con pagos de prueba, usar tickets y abonos con QR, seguir la ubicación de un servicio y administrar el catálogo. Usa datos ficticios. El alcance está en [alcance final](../../reference/final-scope.md) y [requisitos](../../reference/requirements.md).

```mermaid
flowchart LR
    visitante(["Visitante anónimo"])
    pasajero(["Pasajero"])
    cobrador(["Cobrador"])
    admin(["Administrador"])
    sistema["Sistema Berruti<br/>Web, Mobile, API y base de datos"]
    mp["Mercado Pago TEST<br/>(externo)"]
    ia["OpenRouter<br/>(externo)"]
    mapas["Proveedores de mapas<br/>(externos)"]
    visitante -->|"HTTPS: busca viajes, se registra"| sistema
    pasajero -->|"HTTPS: compra, tickets, abonos, ubicación"| sistema
    cobrador -->|"HTTPS desde Mobile: valida QR, publica posición"| sistema
    admin -->|"HTTPS desde Web: administra"| sistema
    sistema -->|"HTTPS, REST/JSON: órdenes de pago"| mp
    pasajero -->|"HTTPS: paga en el checkout"| mp
    sistema -->|"HTTPS, REST/JSON: asistente"| ia
    sistema -->|"HTTPS: teselas y mapa nativo"| mapas
```

Los tramos entre navegador o app y el sistema se detallan en [contenedores](c4-containers.md).

## Actores

Los tres roles autenticados surgen de los atributos `Authorize(Roles = …)` de los controladores de la API y de `visibleTabs.ts` en Mobile. El visitante anónimo usa los controladores sin `Authorize` (catálogo, itinerarios, paradas públicas, mapa público).

| Actor | Qué hace | Cliente |
| --- | --- | --- |
| Visitante anónimo | Busca itinerarios, consulta horarios y el mapa de viajes en curso, se registra o ingresa | Web (`/`, `/horarios`, `/itinerarios`, `/ingreso`, `/registro`); Mobile (pestañas de búsqueda e ingreso) |
| Pasajero | Compra, consulta compras, tickets y abonos, ve la ubicación de un servicio, usa el asistente | Web (`/pasajero/*`) y Mobile |
| Cobrador | Valida tickets y abonos y comparte la posición del ómnibus | Mobile (`validar`, `compartir`); la Web no tiene páginas de cobrador |
| Administrador | Catálogo, operativa, abonos y roles de usuarios | Web (`/admin/*`); en Mobile ve solo las pestañas públicas |

## Sistemas externos

| Sistema | Para qué | Integración | Fuente |
| --- | --- | --- | --- |
| Mercado Pago (solo TEST) | Crear, consultar, cancelar y devolver órdenes; el pasajero paga en el checkout del proveedor | La API llama por HTTPS a `api.mercadopago.com` y `api.mercadolibre.com/users/me`; los clientes abren la URL de checkout. No hay endpoint de webhook en la API | `MercadoPagoCheckoutClient`, `CompraItinerario.razor`, `PurchaseFlow.tsx` |
| OpenRouter | Respuestas del asistente del pasajero | La API llama `POST https://openrouter.ai/api/v1/chat/completions` con clave Bearer | `OpenRouterService`, `ParametrosOpenRouter` |
| Teselas de OpenStreetMap y Leaflet | Fondo de los mapas Web | El navegador las pide por HTTPS (OpenLayers.Blazor en el inicio; LeafletForBlazor en la ubicación y el alta de paradas) | `MapaViajes.razor`, `MapaPosicion.razor` |
| Mapa nativo del dispositivo | Mapa de ubicación en Mobile | `react-native-maps`; sin clave de Google Maps el APK no monta el mapa | `ServiceMap.tsx`, [APK con EAS](../../how-to/mobile-apk-eas.md#límites-conocidos) |

> Inferido: las URL de teselas no figuran en el repositorio; salen de los valores por defecto de las bibliotecas. En Mobile, `react-native-maps` usa Google Maps en Android y Apple Maps en iOS.

Railway y EAS alojan y compilan el sistema; no participan en los casos de uso y se describen en [despliegue](deployment.md).

## Preguntas abiertas

- (owner: TBD) ¿Quién es responsable de mantener esta documentación?
- (owner: TBD) ¿Qué proveedor de teselas y qué condiciones de uso se aceptan para los mapas Web?
