---
title: Ubicación de servicios — estados
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Services/Location/**
  - src/Mobile/src/components/Location/LocationSharing.tsx
verified: 6422ca7
status: current
---

# Estados

Ninguna tabla de ubicación tiene campo de estado. Hay un estado derivado en la API y uno de interfaz en el móvil.

## Estado de demora (`EstadoDemora`)

Se calcula en cada consulta (`UbicacionService.ConsultarAsync`); no se persiste.

```mermaid
flowchart TD
    a{"Hay posición"} -->|no| n["SinDatos: sin posiciones"]
    a -->|si| b{"Antigüedad mayor al umbral"}
    b -->|si| d["SinDatos y desactualizada"]
    b -->|no| c{"Destino configurado"}
    c -->|no| e["SinDatos: sin referencia"]
    c -->|si| f{"Llegada estimada mayor a llegada más tolerancia"}
    f -->|si| g["ConDemora"]
    f -->|no| h["EnHorario"]
```

| Dato | Regla | Valor versionado |
| --- | --- | --- |
| Umbral | Desactualizada si `antigüedad > UmbralDesactualizacionSegundos` | 120 s |
| Destino | Se busca por **nombre** de la parada en `Ubicacion:Destinos` | 10 paradas |
| Llegada estimada | `RecibidaUtc` + distancia en línea recta (haversine, radio 6371 km) / `VelocidadPromedioKmH`, en hora de Uruguay | 60 km/h |
| Demora | Llegada estimada > `servicio.Llegada` + `ToleranciaDemoraMinutos` | 5 min |

Los valores salen de `appsettings.json`; ver [configuración](../../../reference/configuration.md). Renombrar una parada la deja sin estimación.

## Envío del cobrador (Mobile)

```mermaid
stateDiagram-v2
    [*] --> Detenido
    Detenido --> Compartiendo: Compartir [servicio elegido y permiso concedido]
    Compartiendo --> Detenido: Detener
    Compartiendo --> Detenido: segundo plano o permiso revocado
    Compartiendo --> Detenido: error de sesión, permiso, servicio o datos
    Compartiendo --> Detenido: deja de ser cobrador o falla la lectura inicial
    Compartiendo --> Compartiendo: error de red o servidor
```

Código: `LocationSharing.tsx` (`start`, `stop`, `publish`, `stopsSharing` y los efectos de `AppState` y permiso).
