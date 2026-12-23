---
title: Abonos — flujos
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/Abonos*Controller.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/*Abono*.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/Abonos*.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/*Abono*.cs
  - src/Api/API-Berruti/API-Berruti/DTOs/Operational/AbonoDto.cs
  - src/Mobile/src/components/Abonos/**
  - src/Mobile/src/services/Abonos/**
  - src/Web/Web-App/Web-App/Components/Abonos/**
  - src/Web/Web-App/Web-App/Components/Pages/Pasajero/MisAbonos.razor
  - src/Web/Web-App/Web-App/Components/Pages/Admin/*Abonos.razor
  - src/Web/Web-App/Web-App/Services/Abonos/**
verified: 6422ca7
status: current
---

# Flujos

Contratos y códigos HTTP: [api.md](../../../reference/api.md).

## Asignación

```mermaid
sequenceDiagram
    autonumber
    actor Ad as Administrador
    participant W as Web
    participant A as API
    participant D as MySQL
    Ad->>W: origen, destino y mes
    W->>A: GET opciones-itinerario
    A-->>W: itinerarios del mes
    Ad->>W: opcion, correo y viajes
    W->>A: POST asignaciones
    A->>D: pasajero activo y conjunto vigente
    alt datos invalidos, inexistentes o duplicado
        A-->>W: 400, 404 o 409
    else
        A->>D: SaveChanges con conjunto, abonos y auditoria
        alt indice unico rechaza
            A-->>W: 409
        else
            A-->>W: 201
        end
    end
```

El único `SaveChanges` guarda todo o nada. Ante una respuesta ausente, `5xx` o ilegible en una escritura, `AbonosCliente` informa resultado incierto y no confirma éxito.

## Reemplazo por renovación

```mermaid
sequenceDiagram
    autonumber
    participant A as AbonosService
    participant R as AbonosRepository
    participant D as MySQL
    A->>R: ReemplazarAsync
    R->>D: BEGIN
    R->>D: UPDATE vigente a NULL si vigente y no suspendida
    alt 0 filas
        R->>D: ROLLBACK
        R-->>A: YaReemplazado, 409
    else 1 fila
        R->>D: INSERT conjunto, abonos y auditoria
        alt duplicado en el mes
            R->>D: ROLLBACK
            R-->>A: ItinerarioDuplicado, 409
        else
            R->>D: COMMIT
            R-->>A: Reemplazado, 201
        end
    end
```

El `UPDATE` condicional bloquea la fila, así que de dos renovaciones solo una gana. Los errores MySQL 1205 y 1213 se traducen a `409`. No hay reintento automático. La suspensión usa el mismo patrón: `UPDATE` condicional y auditoría en una transacción.

## Validación de un abono

El cobrador, la asignación al servicio y el consumo de tickets están en [flujos de tickets](../tickets-y-validacion/flows.md). El QR de abono se busca solo si no corresponde a ningún ticket.

```mermaid
sequenceDiagram
    autonumber
    participant S as TicketsService
    participant D as MySQL
    S->>D: par de paradas del servicio
    S->>D: UPDATE saldo menos 1 con condiciones
    alt 1 fila
        S->>D: leer saldo en la misma transaccion
        Note over S: valido
    else 0 filas
        S->>D: leer abono por qr_opaco
        alt no existe
            Note over S: codigoInexistente
        else hay motivo
            Note over S: rechazo sin cambios
        else sin motivo
            S->>D: reintentar una vez
        end
    end
```

- Condiciones del `UPDATE`: `saldo > 0`, conjunto vigente y sin suspender, hoy dentro del mes y par de paradas del servicio en cualquier sentido.
- Rechazos en orden: `tramoIncorrecto`, `vencido`, `noVigente`, `suspendido`, `sinSaldo`.
- Si el segundo intento tampoco descuenta ni explica el motivo, responde `500`.
- Sin `idValidacion`, `DescontarAsync` abre su propia transacción. Con clave, participa de la transacción `READ COMMITTED` del registro de la clave.

### Reintento y concurrencia

El reintento con `idValidacion` devuelve la respuesta guardada sin otro descuento; el diagrama está en [flujos de tickets](../tickets-y-validacion/flows.md#validación-con-idvalidacion-y-reintento).

```mermaid
sequenceDiagram
    participant X as Escaneo 1
    participant Y as Escaneo 2
    participant D as MySQL
    X->>D: UPDATE sobre el ultimo viaje
    Y->>D: UPDATE, espera el bloqueo
    D-->>X: 1 fila, saldo 0
    D-->>Y: 0 filas tras el COMMIT
    Note over Y: sinSaldo
```

Dos escaneos con claves distintas y saldo suficiente descuentan dos viajes: es el comportamiento del código.

### Hallazgos

- **El descuento no mira la fecha ni la hora del servicio.** Solo usa su par de paradas (`src/Api/API-Berruti/API-Berruti/Repositories/Operational/AbonosValidacionRepository.cs:16`): un cobrador asignado a un servicio pasado o futuro con ese par puede descontar hoy. [mvp.md](../../mvp.md) habla del "tramo actual".
- **Un interbloqueo o espera vencida al validar no se traduce** como en administración: el controller responde `500`.
- El riesgo de doble descuento por "Escanear otro" está en [flujos de tickets](../tickets-y-validacion/flows.md#hallazgos).
