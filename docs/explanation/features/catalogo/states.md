---
title: Catálogo y oferta de servicios — estados
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Services/Catalogo/CatalogoAdministracionService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Catalogo/CatalogoActivo.cs
  - src/Api/API-Berruti/API-Berruti/Services/Catalogo/CalendarioCatalogo.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/TarifasService.cs
verified: 6422ca7
status: current
---

# Estados

## Baja lógica (`activo`)

No hay reactivación: ningún endpoint vuelve `activo` a `true`. Además del estado propio, `CatalogoActivo.Filtrar` oculta las rutas y excepciones de un bloque dado de baja y las salidas de una ruta dada de baja, sin cambiar sus filas.

### Bloque

```mermaid
stateDiagram-v2
    [*] --> Activo: POST bloques
    Activo --> Activo: PUT
    Activo --> Inactivo: DELETE
```

### Ruta

```mermaid
stateDiagram-v2
    [*] --> Activa: POST rutas
    Activa --> Activa: PUT (paradas solo sin salidas activas)
    Activa --> Inactiva: DELETE
```

### Salida de catálogo

```mermaid
stateDiagram-v2
    [*] --> Activa: POST salidas
    Activa --> Activa: PUT (no cambia de ruta)
    Activa --> Inactiva: DELETE
```

| Transición | Guardas | Código (`CatalogoAdministracionService`) |
| --- | --- | --- |
| Alta de bloque | Clave única; vigencia no invertida | `CrearBloqueAsync` |
| Alta de ruta | Bloque activo; al menos 2 paradas; clave única | `CrearRutaAsync` |
| Alta de salida | Ruta visible; horas crecientes con la primera parada | `CrearSalidaAsync` |
| Baja de bloque, ruta o salida | Que esté visible; si no, 404 | `Eliminar*Async` |

Los feriados y las excepciones se borran físicamente. Paradas, tramos, servicios y tarifas también; las FK `Restrict` frenan el borrado de lo referenciado.

## Estado del día (`EstadoDia`)

No se persiste: `CalendarioCatalogo.Resolver` lo deriva por fecha y bloque, en este orden.

```mermaid
flowchart TD
    a{"Fuera de la vigencia del bloque"} -->|si| f["FueraDeVigencia"]
    a -->|no| b{"El año no tiene feriados"}
    b -->|si| c["CalendarioNoCargado"]
    b -->|no| d{"Hay excepción aplicable"}
    d -->|"SinServicio (tiene prioridad)"| s["SinServicio"]
    d -->|ConsultarAgencia| g["ConsultarAgencia"]
    d -->|no| o["Opera"]
```

Solo `Opera` devuelve tipos de día: domingo o feriado, `DomingosYFeriados`; sábado, `Sabados` y `LunesASabado`; hábil, `LunesAViernes` y `LunesASabado`, más `LunesYViernes` los lunes y viernes.

## Tarifa estimada

```mermaid
stateDiagram-v2
    [*] --> Estimada: generación
    [*] --> Confirmada: POST tarifas o demo
    Estimada --> Confirmada: PUT tarifas
    Estimada --> [*]: DELETE
    Confirmada --> [*]: DELETE
```

| Transición | Código |
| --- | --- |
| Generación | `TarifasEstimadas.Planificar` |
| Alta manual y confirmación | `TarifasService.CrearAsync`, `ActualizarAsync` |
| Borrado | `TarifasService.EliminarAsync` |

`servicio` y `salida` no tienen campo de estado: no existe «cancelado» ni «partido».
