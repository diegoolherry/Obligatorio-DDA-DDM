---
title: Asistente de viajes — visión general
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Controllers/Assistant/**
  - src/Api/API-Berruti/API-Berruti/Services/Assistant/**
  - src/Api/API-Berruti/API-Berruti/Repositories/Assistant/**
  - src/Web/Web-App/Web-App/Components/Assistant/**
  - src/Web/Web-App/Web-App/Services/Assistant/**
verified: 6422ca7
status: current
---

# Asistente de viajes

Chat de la Web donde un pasajero pregunta por horarios y viajes de hoy y mañana. La API arma el contexto con el catálogo, consulta un modelo gratuito en OpenRouter y devuelve texto más sugerencias de compra verificadas contra la búsqueda real de itinerarios.

El botón se muestra a visitantes (invita a ingresar) y a pasajeros. Mobile no tiene asistente.

## Componentes (C4 nivel 3)

```mermaid
flowchart TB
    subgraph web["Web"]
        ui["Asistente.razor"]
        cli["AsistenteCliente"]
    end
    subgraph api["API"]
        ctl["AsistenteController"]
        svc["AsistenteService"]
        repo["MensajesAsistenteRepository"]
        or["OpenRouterService"]
        cat["IBusquedaItinerariosRepository"]
        iti["IItinerariosService"]
    end
    db[("MySQL")]
    ext["OpenRouter (externo)"]
    ui --> cli -->|"HTTPS Bearer"| ctl --> svc
    svc --> repo --> db
    svc --> cat --> db
    svc --> iti
    svc --> or -->|"HTTPS"| ext
```

| Componente | Responsabilidad | Código |
|---|---|---|
| `Asistente.razor` | Panel, mensajes, tarjetas «Comprar este viaje» | `src/Web/Web-App/Web-App/Components/Assistant/Asistente.razor` |
| `AsistenteCliente` | Conversación en memoria del circuito y traducción de errores | `src/Web/Web-App/Web-App/Services/Assistant/AsistenteCliente.cs` |
| `AsistenteController` | Rol `Pasajero`. El dueño sale del token | `src/Api/API-Berruti/API-Berruti/Controllers/Assistant/AsistenteController.cs` |
| `AsistenteService` | Contexto, verificación de sugerencias y persistencia | `src/Api/API-Berruti/API-Berruti/Services/Assistant/AsistenteService.cs` |
| `OpenRouterService`, `ParametrosOpenRouter` | Llamada al proveedor y su configuración | `src/Api/API-Berruti/API-Berruti/Services/Assistant/` |
| `MensajesAsistenteRepository` | Lee y guarda `mensaje_asistente` | `src/Api/API-Berruti/API-Berruti/Repositories/Assistant/MensajesAsistenteRepository.cs` |

## Qué se envía a OpenRouter

`POST chat/completions` (`OpenRouterService.ResponderAsync`, contenido armado en `AsistenteService`):

| Dato | Detalle |
|---|---|
| Clave | `Authorization: Bearer` con `OpenRouter:ApiKey` |
| `model`, `models` | Modelo configurado y alternativas, todos gratuitos |
| `reasoning` | `{"enabled": false}` |
| Mensaje `system` | Instrucciones fijas, fecha y hora local, nombres de paradas con códigos `P1…` y una de dos cosas: los itinerarios del viaje detectado (hasta 30, con horas, precio, transbordo y marca «estimado») o la grilla de salidas futuras de hoy y mañana con tarifas |
| Historial | Los últimos 10 mensajes guardados de la conversación (preguntas y respuestas) |
| Pregunta actual | El texto que escribió el pasajero, sin filtrar |

El código **no** agrega nombre, correo, identificador de usuario ni ID de conversación. Cualquier dato personal que el pasajero escriba en sus mensajes sí se envía. El log de `OpenRouterService` registra solo modelo y motivo de la falla.

## Configuración y límites

Claves y valores por defecto en [configuración](../../../reference/configuration.md). Límites del código:

| Límite | Valor |
|---|---|
| Pregunta | 2 a 1000 caracteres |
| Mensajes de contexto | 10 |
| Sugerencias por respuesta | 3 |
| Búsquedas para verificar marcas | 6 |
| Espera al proveedor / en la Web | 40 s / 45 s |

No hay límite de consultas por usuario ni por tiempo.

## Depende de / lo usan

- Usa: OpenRouter, el catálogo y la búsqueda de itinerarios ([compra y pagos](../compra-y-pagos/README.md)) y la zona horaria de `ParametrosUbicacion`.
- Lo usa: la Web (`MainLayout.razor`). Las sugerencias enlazan a `/itinerarios` con la búsqueda precargada (`BusquedaPrecargada.UrlCompra`). El asistente no compra.
- Requiere una sesión de [cuentas y acceso](../cuentas-y-acceso/README.md).

## Ver también

[Datos](data.md) · [Flujos](flows.md). No hay `states.md`: un mensaje se inserta y no cambia.

## Hallazgos

- `GET /api/asistente/historial/{conversacionId}` existe, pero la Web no lo llama: al recargar se pierde el chat en pantalla y los mensajes siguen guardados.
- El asistente autoriza solo por el rol del token. A diferencia de los repositorios de compra, no comprueba `usuario.activo`.
- El dueño de una conversación se valida leyendo antes de insertar, sin restricción en la base.

> Inferido: dos pasajeros que usaran a la vez el mismo GUID nuevo podrían escribir ambos, cada uno viendo solo sus mensajes.

## Preguntas abiertas

- ¿Cuánto se conservan los mensajes y cómo los borra un pasajero? TBD (owner: equipo).
- ¿Se informa al pasajero que su texto se envía a un tercero? No se encontró aviso en `Asistente.razor`. TBD (owner: equipo).
- ¿Hace falta un límite de consultas por usuario? TBD (owner: equipo).
