---
title: Abonos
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

# Abonos

Un abono es un saldo de viajes mensual para un par de paradas. Se asignan en conjunto: un abono por tramo del itinerario.

- El administrador asigna, renueva, suspende y reactiva conjuntos (Web).
- El pasajero consulta saldos y muestra el QR (Web y Mobile).
- El cobrador valida el QR con el mismo escáner que los [tickets](../tickets-y-validacion/README.md).

Reglas de negocio: [mvp.md](../../mvp.md). Contratos HTTP: [api.md](../../../reference/api.md).

## Componentes (C4 nivel 3)

```mermaid
flowchart TB
    subgraph web["Web"]
        adm["AsignarAbonos y AdministracionAbonos"]
        wm["MisAbonos"]
        cli["AbonosCliente"]
    end
    mm["Mobile MyAbonos"]
    subgraph api["API"]
        ac["AbonosAdministracionController"]
        pc["AbonosController"]
        svc["AbonosService"]
        repo["AbonosRepository"]
        itin["ItinerariosPeriodoService"]
        val["TicketsService"]
        vrepo["AbonosValidacionRepository"]
    end
    db[("MySQL")]
    adm --> cli --> ac --> svc
    wm --> cli
    cli --> pc
    mm --> pc --> svc
    svc --> itin
    svc --> repo --> db
    val --> vrepo --> db
```

| Componente | Responsabilidad | Código |
|---|---|---|
| `AbonosAdministracionController` | `/api/administracion/abonos`, rol `Administrador` | [ver](../../../../src/Api/API-Berruti/API-Berruti/Controllers/Operational/AbonosAdministracionController.cs) |
| `AbonosController` | `GET /api/abonos`, rol `Pasajero` | [ver](../../../../src/Api/API-Berruti/API-Berruti/Controllers/Operational/AbonosController.cs) |
| `AbonosService` | Validaciones, asignación, renovación, suspensión, ocultamiento del QR | [ver](../../../../src/Api/API-Berruti/API-Berruti/Services/Operational/AbonosService.cs) |
| `EstadosAbono`, `FabricaAbonos` | Estado derivado y armado del conjunto | `Services/Operational/` |
| `AbonosRepository` | Escrituras, transacciones y auditoría | [ver](../../../../src/Api/API-Berruti/API-Berruti/Repositories/Operational/AbonosRepository.cs) |
| `AbonosValidacionRepository` | Descuento atómico, invocado por `TicketsService` | [ver](../../../../src/Api/API-Berruti/API-Berruti/Repositories/Operational/AbonosValidacionRepository.cs) |
| Pantallas Web | Administración y consulta | `src/Web/Web-App/Web-App/Components/Pages/`, `Components/Abonos/` |
| Pantallas Mobile | Lista y detalle | `src/Mobile/src/components/Abonos/` |

## Depende de / lo usan

- Usa: [catálogo](../catalogo/data.md) (paradas, tramos, servicios, búsqueda de itinerarios), [cuentas y acceso](../cuentas-y-acceso/data.md) (pasajero, rol, auditoría administrativa).
- Lo usan: [tickets y validación](../tickets-y-validacion/flows.md).
- No usa caché offline: `MyAbonos` consulta la API en cada visita.

El reinicio local (`Data/ReinicioLocal.cs`) siembra un conjunto ficticio con `FabricaAbonos`.

## Ver también

[Datos](data.md) · [Estados](states.md) · [Flujos](flows.md)

## Preguntas abiertas

- TBD (owner: TBD): ¿el descuento debe exigir que el servicio sea del día?
- TBD (owner: TBD): ¿debe existir un historial de usos del abono? Hoy solo queda la respuesta guardada cuando el cliente envía `idValidacion`.
- TBD (owner: TBD): retención de `asignacion_abonos`, `abono` y `validacion_procesada`.
