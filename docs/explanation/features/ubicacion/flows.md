---
title: Ubicación de servicios — flujos
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Controllers/Location/**
  - src/Api/API-Berruti/API-Berruti/Services/Location/**
  - src/Api/API-Berruti/API-Berruti/Repositories/Location/**
  - src/Mobile/src/components/Location/**
  - src/Mobile/src/services/Location/**
verified: 6422ca7
status: current
---

# Flujos

## El cobrador publica una posición

```mermaid
sequenceDiagram
    autonumber
    actor C as Cobrador
    participant M as LocationSharing
    participant API as UbicacionController
    participant DB
    C->>M: elegir servicio y Compartir
    M->>M: comprobar permiso en primer plano
    loop a lo sumo una vez por período
        M->>API: POST servicios/{id}/posiciones
        alt identidad inactiva o servicio no asignado
            API-->>M: 403, detiene el envío
        else servicio inexistente
            API-->>M: 404, detiene el envío
        else coordenadas inválidas
            API-->>M: 400, detiene el envío
        else
            API->>DB: insertar posición con hora del servidor
            API-->>M: 201 con intervalo y periodicidad
        end
    end
    Note over M,API: red o 5xx: mensaje y reintento en el período siguiente o manual
```

El móvil redondea a 6 decimales y toma el período de la última respuesta (30 s al empezar). No hay cola offline ni clave de idempotencia: cada envío aceptado es una fila nueva. Al pasar a segundo plano se detiene.

## El pasajero consulta

```mermaid
sequenceDiagram
    autonumber
    actor P as Pasajero
    participant App as Web o Mobile
    participant API as UbicacionController
    participant DB
    App->>API: GET servicios (página)
    API->>DB: servicios de hoy, o del próximo día con servicios
    API-->>App: página
    P->>App: elegir servicio
    App->>API: GET servicios/{id}
    alt no existe
        API-->>App: 404
    else sin posiciones
        API-->>App: 200 SinDatos con motivo
    else posición desactualizada
        API-->>App: 200 con posición, sin estimación
        Note over App: no la marca como vigente en el mapa
    else posición vigente
        API-->>App: 200 con llegada estimada o motivo
    end
    Note over P,App: error o dato viejo: actualizar o reintentar a mano
```

La página va de 1 en adelante con tamaño de 1 a 50; fuera de eso, 400.

## Mapa público del inicio

```mermaid
sequenceDiagram
    autonumber
    participant Web as Home.razor
    participant API as MapaPublicoController
    participant DB
    Web->>API: GET api/mapa/viajes
    API->>DB: servicios con salida <= ahora <= llegada
    API->>DB: posiciones dentro del umbral
    API-->>Web: solo viajes con posición reciente
    Note over Web: error con mensaje propio, sin refresco periódico
```

«Ahora» es hora de Uruguay para los servicios y UTC para las posiciones. La respuesta anónima no incluye identidad del cobrador ni datos de pasajeros.
