---
title: 0011 — Bibliotecas de mapas en Web y Mobile
owner: TBD
sources:
  - src/Web/Web-App/Web-App/Web-App.csproj
  - src/Web/Web-App/Web-App/Components/Ui/MapaViajes.razor
  - src/Web/Web-App/Web-App/Components/Ui/ViajesMapa.cs
  - src/Web/Web-App/Web-App/Components/Ui/MapaPosicion.razor
  - src/Web/Web-App/Web-App/Components/Pages/Home.razor
  - src/Mobile/src/components/Location/ServiceMap.tsx
  - src/Mobile/package.json
verified: 6422ca7
status: current
---

# 0011. Bibliotecas de mapas en Web y Mobile

- **Estado:** accepted
- **Fecha:** 2026-12-09 (cambio del mapa del inicio); LeafletForBlazor elegida el 2026-12-03 y `react-native-maps` el 2026-12-07
- **Decisores:** Diego (mapa del inicio y `react-native-maps`); «el equipo» para LeafletForBlazor ([backlog](../../tasks.json), FIN-016 y FIN-020; [seguimiento de FIN-029](../../../odd/tasks/fin-029-mapa-inicio.md))
- **Afecta:** Web y Mobile

## Contexto

LeafletForBlazor ya mostraba la ubicación del servicio. En el mapa público del inicio duplicaba marcadores y mezclaba capas entre mapas porque comparte estado en su módulo JavaScript.

## Decisión

Inicio: OpenLayers.Blazor 2.6.0, sin refresco periódico. Ubicación del servicio y alta de paradas: LeafletForBlazor. Mobile: `react-native-maps`; sin clave de Google Maps el APK oculta el mapa.

## Alternativas consideradas

| Opción | Por qué no |
| --- | --- |
| Leaflet directo con `IJSRuntime` para el inicio | Descartada por Diego; la fuente no registra el motivo. |
| Recarga completa en las páginas con mapa | Descartada por Diego; la fuente no registra el motivo. |

## Consecuencias

- La Web mantiene dos bibliotecas de mapas, con orden de coordenadas opuesto (OpenLayers usa longitud, latitud).
- `ol.js` está copiado en `wwwroot/lib/ol`.
- El mapa del inicio se actualiza solo al recargar.

## En el código

- [`Web-App.csproj`](../../../src/Web/Web-App/Web-App/Web-App.csproj): `OpenLayers.Blazor` 2.6.0 y `LeafletForBlazor` 4.2.0.6.
- [`MapaViajes.razor`](../../../src/Web/Web-App/Web-App/Components/Ui/MapaViajes.razor) y [`MapaPosicion.razor`](../../../src/Web/Web-App/Web-App/Components/Ui/MapaPosicion.razor).
- [`ServiceMap.tsx`](../../../src/Mobile/src/components/Location/ServiceMap.tsx): `mapAvailable`.
