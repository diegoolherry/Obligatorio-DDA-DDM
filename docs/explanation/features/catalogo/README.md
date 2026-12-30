---
title: Catálogo y oferta de servicios — visión general
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Controllers/Catalogo/**
  - src/Api/API-Berruti/API-Berruti/Services/Catalogo/**
  - src/Api/API-Berruti/API-Berruti/Repositories/Catalogo/**
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/ParadasController.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/ParadasPublicasController.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/TramosController.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/ServiciosController.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/SalidasController.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/Operational/TarifasController.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/ParadasService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/TramosService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/ServiciosService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/SalidasService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/TarifasService.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/ParadasRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/TramosRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/ServiciosRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/SalidasRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/TarifasRepository.cs
  - src/Api/API-Berruti/API-Berruti/Services/Vehiculos/**
  - src/Api/API-Berruti/API-Berruti/Data/Catalogo/**
  - src/Web/Web-App/Web-App/Components/Admin/Catalogo/**
  - src/Web/Web-App/Web-App/Components/Pages/Admin/AdministracionCatalogo.razor
  - src/Web/Web-App/Web-App/Components/Pages/Admin/AdministracionOperativa.razor
  - src/Web/Web-App/Web-App/Components/Pages/Horarios.razor
verified: 6422ca7
status: current
---

# Catálogo y oferta de servicios

Mantiene el horario publicado (bloques, rutas, salidas, calendario) y la oferta operativa que se vende (paradas, tramos, salidas fechadas, servicios, tarifas, vehículos y asientos).

## Tres «salidas» distintas

| Concepto | Tabla | Qué es |
| --- | --- | --- |
| Salida de catálogo (`SalidaCatalogo`) | `salida_catalogo` | Horario recurrente de una ruta para un tipo de día. No tiene fecha ni asientos. |
| Salida operativa (`Salida`) | `salida` (`SA-`) | Un ómnibus en una fecha: vehículo, paradas ordenadas e inventario de asientos. |
| Servicio (`Servicio`) | `servicio` | Unidad que se vende: un `Tramo` (origen, destino) con hora de salida y llegada. Una salida operativa tiene un servicio por cada par de paradas con hora. |

Además, la propiedad `Servicio.Salida` es la fecha y hora de partida, no una referencia a la salida operativa (esa es `SalidaId`). Un servicio cargado a mano no tiene `SalidaCatalogoId` ni, por esa vía, `SalidaId`.

## Casos de uso

| Caso de uso | Acceso | Entrada |
| --- | --- | --- |
| Consultar horarios publicados y salidas de un día | Anónimo | `CatalogoController`; Web `Horarios.razor` |
| Listar paradas para buscar | Anónimo | `ParadasPublicasController` |
| Administrar bloques, rutas, salidas, feriados y excepciones | `Administrador` | `CatalogoAdministracionController`; Web `AdministracionCatalogo.razor` |
| Generar servicios fechados | `Administrador` | `GeneracionServiciosController` (sin pantalla en Web ni Mobile) |
| Administrar paradas, tramos, servicios, tarifas y vehículo de una salida | `Administrador` | Controllers de `Operational`; Web `AdministracionOperativa.razor` |
| Cargar el máximo de parados de cada modelo de vehículo (0 a 50) | `Administrador` | `SalidasController`; Web `AdministracionOperativa.razor`, sección «Lugares parados por vehículo» (`SeccionMaximoParados`) |

Contratos HTTP: [API implementada](../../../reference/api.md).

## Componentes (C4 nivel 3)

```mermaid
flowchart TB
    web["Web Blazor"]
    subgraph api["API"]
        cat["CatalogoController y Administracion"]
        gen["GeneracionServiciosController"]
        op["Controllers operativos"]
        catsvc["CatalogoService y AdministracionService"]
        gensvc["GeneracionServiciosService"]
        cal["CalendarioCatalogo"]
        opsvc["Services operativos"]
        veh["Services/Vehiculos"]
        repo["Repositories"]
    end
    db[("MySQL")]
    json["horarios-invierno-2026.json"]
    web --> cat
    web --> op
    cat --> catsvc --> repo
    gen --> gensvc --> repo
    op --> opsvc --> repo
    catsvc --> cal
    gensvc --> cal
    gensvc --> veh
    opsvc --> veh
    catsvc --> json
    repo --> db
```

| Componente | Responsabilidad | Código |
| --- | --- | --- |
| `CalendarioCatalogo` | Decide qué tipos de día corren en una fecha | `Services/Catalogo/CalendarioCatalogo.cs` |
| `CatalogoActivo` | Filtra bajas lógicas en cascada | `Services/Catalogo/CatalogoActivo.cs` |
| `GeneracionServiciosService` | Crea salidas, asientos, servicios, tramos y tarifas estimadas | `Services/Catalogo/GeneracionServiciosService.cs` |
| `InventarioSalida`, `PlanosAsientos`, `ReasignacionVehiculo` | Reglas puras de asientos | `Services/Vehiculos/` |
| `HorariosPublicados`, `EstimadorHoras`, `SalidasCompartidas` | Transcripción, horas estimadas y ómnibus compartidos | `Data/Catalogo/` |
| Seeds | Demo local y 2027 | `Data/ReinicioLocal.cs`, `Data/SeedDemostracion2027.cs`, `Data/EscenarioOperativoDemo.cs` |

## Depende de / lo usan

- Depende de MySQL y de los parámetros [`Ubicacion:ZonaHoraria`](../../../reference/configuration.md) (seeds).
- Lo usan: [compra y pagos](../compra-y-pagos/README.md) (servicios, tarifas, asientos), [ubicación](../ubicacion/README.md) (servicios y paradas) y abonos.
- La ocupación y las retenciones las escribe compra: [datos de compra y pagos](../compra-y-pagos/data.md).

## Ver también

[Datos](data.md) · [Estados](states.md) · [Flujos](flows.md) · [Modelo de datos](../../data-model.md)

## Hallazgos

Rutas relativas a `src/Api/API-Berruti/API-Berruti`. Surgen de leer el código; no se ejecutaron pruebas. Los marcados como resueltos se corrigieron después.

1. **Resuelto (FIN-049): editar o dar de baja una ruta borraba su vehículo.** `ActualizarRutaAsync` y `Copia` de `Services/Catalogo/CatalogoAdministracionService.cs` ahora conservan `VehiculoId`. Las rutas que ya habían quedado sin vehículo se reparan asignándolo en `/admin/catalogo`. Pruebas: `tests/RouteCatalog/RouteVehicleChecks.cs`.
2. **Resuelto (FIN-049): una ruta creada por la API quedaba sin vehículo y no había cómo asignarlo.** `RutaEscrituraDto.VehiculoId` (opcional) lo asigna al crear o editar, y la Web lo exige al crear. Una ruta creada por la API sin `vehiculoId` sigue sin vehículo y corta la generación (`VehiculoDe`) hasta asignarle uno.
3. **Cambiar horas y volver a generar duplica servicios.** La clave de repetición incluye la hora (`GeneracionServiciosService.cs:124`): se agregan servicios nuevos a la salida existente y los anteriores siguen a la venta.
4. **Los cambios de calendario y las bajas no afectan lo generado.** La búsqueda lee `servicio` sin mirar `activo`, feriados ni excepciones (`Repositories/Operational/BusquedaItinerariosRepository.cs:12`).
5. **Servicios y tramos se editan sin mirar ventas.** `Services/Operational/ServiciosService.cs:18` cambia tramo, horas y capacidad; `TramosService.cs:27` cambia origen y destino. El borrado sí lo frena la FK de `tramo_intento_compra`.
6. **Las tarifas pueden superponerse.** `Services/Operational/TarifasService.cs` (`ValidarAsync`) no lo valida; la búsqueda elige la de `VigenteDesde` más reciente (`ItinerariosService.cs`, `Combinar`).
7. **Auditoría parcial.** No se auditan el ABM de bloques y rutas, la baja de paradas (`Services/Operational/ParadasService.cs:28`) ni el cambio de vehículo (`Controllers/Operational/SalidasController.cs:27`).
8. **Comentario desactualizado:** `Services/Vehiculos/InventarioSalida.cs:7` dice que la reasignación no está implementada; lo está en `SalidasRepository.ReasignarVehiculoAsync`.

## Preguntas abiertas

- TBD (owner: equipo): ¿qué pasa con los servicios ya generados o vendidos ante un feriado, excepción, baja o cambio de hora?
- Resuelta (FIN-049): el vehículo de una ruta se asigna desde `/admin/catalogo` o con `vehiculoId` en `POST`/`PUT` de rutas; vale para las salidas que se generen después.
- TBD (owner: equipo): ¿deben rechazarse tarifas superpuestas?
