---
title: Catálogo y oferta de servicios — flujos
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Services/Catalogo/**
  - src/Api/API-Berruti/API-Berruti/Repositories/Catalogo/**
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/SalidasRepository.cs
  - src/Api/API-Berruti/API-Berruti/Services/Vehiculos/ReasignacionVehiculo.cs
verified: 6422ca7
status: current
---

# Flujos

## Generar servicios fechados

```mermaid
sequenceDiagram
    autonumber
    actor A as Administrador
    participant C as GeneracionServiciosController
    participant S as GeneracionServiciosService
    participant DB
    A->>C: POST servicios (desde, hasta)
    C->>S: GenerarAsync(actor)
    S->>DB: leer catálogo activo, vehículos, tramos, existentes
    alt rango inválido, mayor a 366 días o posterior al último año con feriados
        S-->>C: ArgumentException
        C-->>A: 400
    else ruta que opera sin vehículo
        S-->>C: GeneracionNoPosibleException
        C-->>A: 409 sin guardar nada
    else
        loop cada fecha, bloque en estado Opera y salida del día
            S->>S: planificar salida, asientos y servicios que faltan
        end
        S->>S: tarifas estimadas faltantes
        S->>DB: transacción: contador SA- FOR UPDATE, altas y auditoría
        alt bloqueo, interbloqueo o duplicado (1205, 1213, 1062)
            DB-->>S: rollback
            C-->>A: 409, reintentar
        else
            C-->>A: 200 con creados y existentes
        end
    end
```

- **Idempotencia:** salidas por (salida de catálogo, fecha); servicios por (salida de catálogo, tramo, hora). Los índices `ux_salida_generada` y `ux_servicio_generado` la respaldan. Cambiar una hora rompe la coincidencia: ver hallazgo 3 en el [README](README.md).
- **Feriados y excepciones:** se evalúan por fecha y bloque al generar ([estado del día](states.md)); un feriado corre el horario de domingos. Cargarlos después no modifica lo generado.
- **Ómnibus compartidos:** si la salida portadora de `SalidasCompartidas` corre ese día, la absorbida no genera salida propia.
- **Paradas sin hora:** tienen `parada_salida` pero no servicios; las rutas incompletas vuelven en `RutasSinHorasCompletas`.
- Los seeds llaman al mismo service por lotes y sin actor (sin auditoría); cada lote es una transacción.

## Baja en el catálogo con ventas hechas

```mermaid
sequenceDiagram
    autonumber
    actor A as Administrador
    participant API
    participant DB
    actor P as Pasajero
    A->>API: DELETE bloque, ruta o salida
    alt ya dada de baja o inexistente
        API-->>A: 404
    else
        API->>DB: activo = false
        API-->>A: 204
    end
    P->>API: buscar itinerarios
    API->>DB: leer servicios ya generados
    API-->>P: los sigue ofreciendo
    Note over DB: tickets, retenciones y salidas no cambian
```

La baja deja de mostrar el horario y de generar; no cancela, reembolsa ni avisa. Una generación posterior tampoco borra nada. Cada escritura va en una transacción con `innodb_lock_wait_timeout = 3`; un conflicto responde 409.

## Cambiar el vehículo de una salida

```mermaid
sequenceDiagram
    autonumber
    actor A as Administrador
    participant Web as AdministracionOperativa
    participant S as SalidasService
    participant R as SalidasRepository
    participant DB
    A->>Web: elegir vehículo
    Web->>S: PUT salidas/{id}/vehiculo
    alt vehículo inexistente
        S-->>Web: 400
    else
        S->>R: ReasignarVehiculoAsync
        R->>DB: transacción READ COMMITTED, salida FOR UPDATE
        R->>DB: asientos vendidos y retenidos (también vencidos)
        alt salida inexistente
            R-->>Web: 404
        else un asiento usado no existe en el plano nuevo
            R-->>Web: 409 sin cambios
        else
            R->>DB: ajustar asientos, vehículo y capacidad de servicios automáticos
            R-->>Web: 200
        end
    end
    Note over R,DB: espera de bloqueo agotada responde 409
```

Los números de asiento se conservan. El cambio no se audita. El máximo de parados pasa a ser el del modelo nuevo: los tickets y las reservas parados vigentes se conservan (FIN-048).
