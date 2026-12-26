---
title: Ubicación de servicios — visión general
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Controllers/Location/**
  - src/Api/API-Berruti/API-Berruti/Services/Location/**
  - src/Api/API-Berruti/API-Berruti/Repositories/Location/**
  - src/Api/API-Berruti/API-Berruti/Models/Location/**
  - src/Web/Web-App/Web-App/Components/Pages/Pasajero/UbicacionServicio.razor
  - src/Web/Web-App/Web-App/Components/Ui/Mapa*.razor
  - src/Mobile/src/components/Location/**
  - src/Mobile/src/services/Location/**
  - src/Mobile/src/app/ubicacion.tsx
  - src/Mobile/src/app/compartir.tsx
verified: 6422ca7
status: current
---

# Ubicación de servicios

El cobrador publica desde su celular la posición del servicio que tiene asignado; el pasajero consulta la última posición recibida y una llegada estimada; el inicio web muestra los viajes en curso. Los parámetros y datos son académicos (`DatosFicticios`).

| Caso de uso | Acceso | Cliente |
| --- | --- | --- |
| Listar servicios asignados y publicar posición | `Cobrador` | Mobile `compartir.tsx` → `LocationSharing` |
| Listar servicios y consultar la ubicación | `Pasajero` | Mobile `ubicacion.tsx` → `ServiceLocation`; Web `UbicacionServicio.razor` |
| Ver viajes en curso en el mapa | Anónimo | Web `Home.razor` → `MapaViajes` |

Contratos HTTP: [API implementada](../../../reference/api.md).

## Componentes (C4 nivel 3)

```mermaid
flowchart TB
    mobile["Mobile Expo"]
    web["Web Blazor"]
    gps["expo-location (externo)"]
    osm["Mapas: Leaflet, OpenLayers, react-native-maps"]
    subgraph api["API"]
        uc["UbicacionController"]
        mc["MapaPublicoController"]
        svc["UbicacionService"]
        par["ParametrosUbicacion"]
        repo["UbicacionRepository"]
    end
    db[("MySQL")]
    gps --> mobile
    mobile --> uc
    web --> uc
    web --> mc
    uc --> svc
    mc --> svc
    svc --> par
    svc --> repo --> db
    mobile --> osm
    web --> osm
```

| Componente | Responsabilidad | Código |
| --- | --- | --- |
| `UbicacionService` | Autorización por asignación, validación, antigüedad y demora | `Services/Location/UbicacionService.cs` |
| `ParametrosUbicacion` | Sección `Ubicacion`; un valor inválido detiene el arranque | `Services/Location/ParametrosUbicacion.cs` |
| `LocationService` | Cliente HTTP móvil y validación de respuestas | `src/Mobile/src/services/Location/LocationService.ts` |
| `LocationSharing` | Permiso, lectura GPS y envío en primer plano | `src/Mobile/src/components/Location/LocationSharing.tsx` |

## Depende de / lo usan

- Usa `servicio`, `tramo`, `parada`, `ruta` y `salida_catalogo` de [catálogo](../catalogo/data.md) y `usuario` de [cuentas y acceso](../cuentas-y-acceso/data.md).
- La asignación también la consulta la validación de tickets (`Repositories/Operational/TicketsRepository.cs`).
- Configuración: [sección `Ubicacion`](../../../reference/configuration.md).

## Ver también

[Datos](data.md) · [Estados](states.md) · [Flujos](flows.md)

## Hallazgos

Rutas relativas a `src/Api/API-Berruti/API-Berruti`, salvo las que empiezan con `src/`. Surgen de leer el código.

1. **No hay forma administrativa de asignar un cobrador.** El único escritor de `cobrador_servicio` es el seed (`Data/ReinicioLocal.cs:170`). Los servicios generados o creados después quedan sin asignación y nadie puede publicar su posición.
2. **La publicación no mira el horario.** `Services/Location/UbicacionService.cs:37` (`PublicarAsync`) acepta posiciones de un servicio asignado de cualquier fecha.
3. **La periodicidad solo se informa.** El servidor no limita la frecuencia; `cumplePeriodicidad` es informativo y el máximo de un envío por período lo aplica el móvil.
4. **Cualquier pasajero consulta cualquier servicio**, y el mapa anónimo expone posiciones de viajes en curso (`Controllers/Location/MapaPublicoController.cs:9`); no se comprueba compra.
5. **Borrar un servicio borra su historial:** la FK en cascada elimina asignaciones y posiciones (`Data/BerrutiDbContext.cs`, `fk_cobrador_servicio_servicio`, `fk_posicion_asignacion`).
6. **Sin refresco automático:** el pasajero actualiza a mano y el mapa del inicio se lee una vez por carga (`src/Web/Web-App/Web-App/Components/Pages/Home.razor`).

## Preguntas abiertas

- TBD (owner: equipo): ¿quién asigna cobradores a los servicios?
- TBD (owner: equipo): ¿cuánto se conservan las posiciones?
- TBD (owner: equipo): ¿la consulta debe limitarse a pasajeros con ticket?
