---
title: Asistente de viajes — flujos
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Controllers/Assistant/**
  - src/Api/API-Berruti/API-Berruti/Services/Assistant/**
  - src/Api/API-Berruti/API-Berruti/Repositories/Assistant/**
  - src/Web/Web-App/Web-App/Services/Assistant/**
verified: 6422ca7
status: current
---

# Flujos

## Pregunta al asistente

```mermaid
sequenceDiagram
    autonumber
    participant W as Web
    participant API as AsistenteService
    participant DB as MySQL
    participant P as OpenRouter
    W->>API: POST /api/asistente/enviar (conversacionId, pregunta)
    API->>DB: leer dueño e historial propio
    alt conversación de otro pasajero
        API-->>W: 404
    else propia o nueva
        API->>DB: paradas, salidas, tarifas e itinerarios
        API->>P: system, hasta 10 mensajes y la pregunta
        alt falla del proveedor
            P-->>API: error, timeout o sin contenido
            API-->>W: 502, no se guarda nada
        else responde
            P-->>API: texto con marcas VIAJE
            API->>DB: verificar sugerencias con la búsqueda real
            API->>DB: releer dueño
            alt la tomó otro pasajero mientras tanto
                API-->>W: 404
            else sigue libre o propia
                API->>DB: guardar pregunta y respuesta juntas
                API-->>W: 200 respuesta y sugerencias
            end
        end
    end
```

### Cómo se arma el contexto

1. Busca, desde la pregunta hacia atrás en los mensajes del pasajero, el último que nombre dos paradas. El día es mañana si la pregunta o ese mensaje dicen «mañana», si no hoy (`DetectarViajeAsync`).
2. Con viaje detectado manda solo sus itinerarios futuros. Sin viaje, manda la grilla de salidas futuras de hoy y mañana que tengan tarifa vigente (`ArmarSistemaAsync`).

### Qué se verifica de la respuesta

- Una marca `[[VIAJE …]]` genera sugerencia solo si usa códigos conocidos, fecha de hoy o mañana y una hora que existe como salida futura en `IItinerariosService.BuscarAsync`.
- Con viaje detectado, las horas reales nombradas en el texto también generan sugerencias, salvo las que se leen como llegada.
- El texto del modelo **no** se valida: solo las tarjetas de sugerencia están verificadas. El panel siempre enlaza a «Buscar itinerario».

## Fallos

| Situación | API | Web (`AsistenteCliente`) |
|---|---|---|
| Sin `OpenRouter:ApiKey`, HTTP no exitoso, timeout de 40 s, JSON inválido o sin contenido | `502` genérico | «No disponible», enlace a Buscar itinerario |
| Respuesta que queda vacía y sin sugerencias | `502` | Igual |
| Pregunta inválida o conversación vacía | `400` | Pide una pregunta de 2 a 1000 caracteres |
| Conversación ajena | `404` | Empieza un chat nuevo |
| Sesión inválida | `401` | Descarta la sesión y pide ingresar |
| Otra excepción | `500` genérico | «No disponible» |

La API no reintenta. OpenRouter puede probar los modelos alternativos enviados en `models`. La Web conserva la pregunta escrita si falla, así el reintento es manual. No hay clave de idempotencia: si la respuesta se pierde después de guardar, reenviar agrega otro par.

## Historial

`GET /api/asistente/historial/{conversacionId}` devuelve los mensajes propios en orden. Una conversación inexistente o ajena responde el mismo `404`. La Web no usa esta ruta.
