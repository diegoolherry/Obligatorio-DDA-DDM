---
title: Tickets y validación — flujos
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/TicketsController.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/ValidacionesTicketController.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/TicketsService.cs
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

# Flujos

Contratos y códigos HTTP: [api.md](../../../reference/api.md).

## Escaneo de un ticket

```mermaid
sequenceDiagram
    autonumber
    actor C as Cobrador
    participant M as Mobile
    participant A as API
    participant D as MySQL
    C->>M: elige servicio y escanea
    M->>A: POST /api/validaciones-ticket
    A->>D: buscar cobrador activo y asignacion
    alt sin asignacion
        A-->>M: 403 sin leer ni consumir
    else asignado
        A->>D: UPDATE ticket condicional
        A->>D: leer ticket por qr_opaco
        alt afecto una fila
            A-->>M: 200 valido
        else es un ticket
            A-->>M: 200 anuladoPorDevolucion, tramoIncorrecto, yaUtilizado o vencido
        else no es un ticket
            A->>A: buscar como abono
            A-->>M: 200 resultado de abono o codigoInexistente
        end
    end
```

El recorrido de abono está en [sus flujos](../abonos/flows.md#validación-de-un-abono). Sin identidad válida la API responde `401`; código o servicio vacíos e `idValidacion` mal formado, `400`. Si el ticket cumple todas las condiciones y no se consumió, el servicio lanza una excepción (`500`): nunca informa éxito.

## Validación con `idValidacion` y reintento

```mermaid
sequenceDiagram
    autonumber
    participant M as Mobile
    participant A as API
    participant D as MySQL
    M->>A: POST con idValidacion nuevo
    A->>D: BEGIN READ COMMITTED
    A->>D: INSERT validacion_procesada
    A->>D: efecto sobre ticket o abono
    A->>D: UPDATE respuesta_json y COMMIT
    A--xM: la respuesta se pierde
    M->>A: Reintentar con el mismo idValidacion
    A->>D: BEGIN e INSERT
    D-->>A: clave duplicada 1062
    A->>D: ROLLBACK y leer respuesta guardada
    alt mismo cobrador
        A-->>M: 200 respuesta guardada, sin efecto nuevo
    else otro cobrador
        A-->>M: 409
    end
```

- Si el efecto falla, la transacción revierte también la clave. El repositorio hace hasta 3 intentos solo cuando la fila duplicada ya no está.
- Sin `idValidacion`, el consumo del ticket es el `UPDATE` solo, sin transacción explícita.
- Mobile genera un UUID por escaneo y lo reutiliza en **Reintentar**, disponible ante fallos `network`, `server`, `invalidResponse` y `cancelled`.
- En Mobile (FIN-048), un resultado `valido` de un ticket parado agrega «Va parado» al mensaje; los demás resultados no cambian.

### Hallazgos

- **"Escanear otro" tras un error de red pierde la clave** (`src/Mobile/src/components/TicketValidation/TicketValidationScreen.tsx:228`, `TicketValidationFlow.ts:99`). Releer el mismo QR crea otro `idValidacion`: un ticket respondería `yaUtilizado`, pero un abono descontaría una segunda unidad si la primera solicitud se aplicó.
- **Mobile no trata el `409`:** cae en `invalidResponse`, con mensaje de resultado desconocido y opción de reintentar (`TicketValidationService.ts`, `validate`).

## Validaciones concurrentes

```mermaid
sequenceDiagram
    participant X as Escaneo 1
    participant Y as Escaneo 2
    participant D as MySQL
    X->>D: UPDATE ticket con usado_utc nulo
    Y->>D: UPDATE sobre la misma fila, espera el bloqueo
    D-->>X: 1 fila, confirmado
    D-->>Y: 0 filas, reevalua usado_utc
    Y->>D: leer ticket
    Note over Y: yaUtilizado
```

Con la misma clave, el segundo pedido espera antes, en el `INSERT` de la clave primaria. El nivel `READ COMMITTED` permite que la lectura del rechazo vea lo último confirmado.

## Mostrar tickets sin conexión

El diseño está en [offline-first-mobile.md](../../offline-first-mobile.md).

```mermaid
sequenceDiagram
    participant M as MyTickets
    participant A as API
    participant S as TicketsCache
    M->>A: GET /api/tickets
    alt respuesta correcta
        A-->>M: vigentes y anteriores
        M->>S: replace(subject, lista)
    else fallo de red
        M->>S: load(subject)
        alt hay copia valida del mismo usuario
            S-->>M: lista con fecha, aviso de copia
        else
            M-->>M: error con Reintentar
        end
    else 401, 403, 5xx u otra respuesta
        M-->>M: error, no usa la copia
    end
```

Al cambiar la sesión, `notifySessionChanged` llama a `TicketsCache.clear`: borra la copia salvo que sea del usuario actual.
