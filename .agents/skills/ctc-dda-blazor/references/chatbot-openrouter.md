# Chatbot con IA (OpenRouter): material docente y límites

## Fuente y alcance

- `DDA_Chatbot_Equipments_OpenRouter.pptx`, DDA CTC 2026, 42 diapositivas. El usuario aportó el archivo el 2026-12-03 y se inspeccionó directamente su texto extraído; no es un extracto NotebookLM. Los números de diapositiva siguen el orden del archivo; el pie impreso de algunas diapositivas difiere en uno. No se ejecutó el código de las diapositivas.
- [Maquinaria-Mobile-API, commit `f1f8113`](https://github.com/GuyaSuna/Maquinaria-Mobile-API/commit/f1f81130f993c6dd3f560af556df85d08b3d3660): implementación del mismo ejercicio, aportada por el usuario como ejemplo del profesor. Se inspeccionó el diff, salvo el archivo `OpenRouterService.cs`, que quedó fuera del fragmento leído; para ese servicio la fuente es la presentación.

Caso docente: chatbot genérico ("Sos un profesor de programación.") agregado a la API de Equipments, con historial en MySQL y página `/chat` en Blazor.

## Decisión del proyecto

Berruti adopta el patrón en `FIN-022` (asistente para pasajeros sobre horarios y viajes). Fuente: Diego, 2026-12-03, en el chat de trabajo; registro en [backlog](../../../../docs/tasks.json).

| Tema | Decisión vigente | Desvío respecto de la clase |
| --- | --- | --- |
| Proveedor | OpenRouter, modelo `openrouter/free`, por HTTP desde la API. | Igual a la clase. |
| Clave | `OpenRouter:ApiKey` en `IConfiguration` (user-secrets o variable de entorno `OpenRouter__ApiKey`), como `MercadoPago:AccessToken`. Nunca en Blazor ni en Git. | La clase usa `.env` con DotNetEnv y pide no usar user-secrets (diap. 11). Se sigue el patrón ya existente en la API para no sumar una dependencia. |
| Datos del sistema | Antes de llamar a OpenRouter, `ChatService` arma el mensaje `system` con paradas y salidas de hoy y mañana (horarios y tarifas) obtenidas de los servicios del catálogo, e indica responder solo con esos datos. | La clase usa un `system` fijo y el modelo responde con su propio conocimiento. Extensión del desafío «Personalidad» (diap. 40). |
| Historial | MySQL, como la clase: mensajes por `ConversacionId`, pregunta y respuesta guardadas juntas, últimos 10 enviados a la IA. Cada conversación pertenece a un pasajero. | La clase no asocia conversaciones a usuarios; aquí es obligatorio (desafío «Seguridad», diap. 40). |
| Autorización | Endpoints con `[Authorize]` y rol pasajero; un pasajero no lee ni continúa conversaciones ajenas, con prueba automatizada. | El ejemplo no exige autenticación y cualquiera con el GUID lee el historial. |
| Contratos | DTO propios de nuestra API para Blazor y DTO separados para el JSON de OpenRouter. | El commit reutiliza `MensajeDto` con `[JsonPropertyName("role")]` para ambos, lo que ata el contrato al proveedor. |
| Migración | Migración EF Core revisada antes de aplicar, con script SQL generado en `scripts/database/`. | La clase pide revisar la migración (diap. 15); el script versionado es regla del proyecto. |

Pendiente: la variante para administradores con estadísticas queda para después de `MVP-007`.

**Límite aceptado.** Las instrucciones del `system` reducen, pero no impiden, que el modelo invente horarios. La pantalla ofrece siempre el acceso a «Buscar itinerario» para confirmar. Los modelos gratuitos tienen contexto limitado: con el catálogo completo de `FIN-017`, el contexto se acota a hoy y mañana y se resume por ruta.

## Enseñado/aplicado en la presentación

| Diap. | Concepto |
| --- | --- |
| 2–4 | Consumir un modelo gratuito por HTTP sin entrenar una IA. Arquitectura: Blazor → Controller → `ChatService` → Repository + EF / `OpenRouterService`. La clave queda exclusivamente en la API. |
| 5 | `openrouter/free` elige un modelo gratuito disponible y no garantiza siempre el mismo. El plan gratuito indica 50 solicitudes por día; puede haber errores 429. |
| 7–9 | `POST https://openrouter.ai/api/v1/chat/completions` con `Authorization: Bearer`, body `{ model, messages }`. Roles `system`, `user`, `assistant`. La «memoria» es reenviar el historial. Respuesta en `choices[0].message.content`. |
| 12–17 | Entidad `ChatMessage` (`Id`, `ConversacionId`, `Rol`, `Contenido`, `Fecha` UTC), `DbSet` en el DbContext existente, migración que solo agrega la tabla, `IChatRepository` con `GetByConversacionAsync` y `AddPairAsync` (pregunta y respuesta en un único `SaveChangesAsync`). |
| 18–19 | DTO de entrada con `[Required]`, `[MinLength(2)]`, `[MaxLength(2000)]`; `[ApiController]` responde 400. DTO de salida con solo `Rol` y `Contenido`. |
| 20–22 | `OpenRouterService` con `HttpClient` y `IConfiguration` por DI, `PostAsJsonAsync`, lectura con `JsonDocument`. Diferencia entre API Key, JWT y el esquema Bearer. |
| 23–26 | `ChatService`: valida `ConversacionId`, recupera historial, envía `system` + `TakeLast(10)` + pregunta nueva, y guarda solo si la IA respondió. |
| 27–29 | `ChatController` (`POST api/chat/enviar`, `GET api/chat/historial/{id:guid}`): 400 ante `ArgumentException`, 502 ante `HttpRequestException`. Registro con `AddScoped` y `AddHttpClient<OpenRouterService>()`. |
| 30 | Probar primero en Postman; si la API exige JWT, enviar el token. |
| 31–36 | Blazor: DTO repetidos en la Web, `ChatApiService` con `HttpClient`, `Chat.razor` con estado de carga, error sin detalles internos, botón deshabilitado mientras responde y «Nuevo chat» con un `Guid` nuevo. |
| 38–39 | Pruebas: contexto, persistencia, conversaciones separadas y manejo de error. Errores frecuentes: 401/429 de OpenRouter, puerto, DI y migraciones. |
| 40–41 | Desafíos y faltantes para producción: personalidad, lista de chats, seguridad por usuario, límites por usuario, tiempos de espera y no enviar datos sensibles a modelos externos. |

## Cuidados al copiar el ejemplo

- El código asigna `DefaultRequestHeaders.Authorization` en cada llamada y no define tiempo de espera; preferí configurar el encabezado al registrar el `HttpClient` o en el `HttpRequestMessage`, y fijá un `Timeout`.
- `JsonDocument` implementa `IDisposable`: usá `using`.
- El commit valida `[MinLength(1)]` y `[MaxLength(1000)]`, distinto de las diapositivas; el proyecto define sus propios límites y los aplica igual en API y Web.
- La migración `AddChatMessage` del commit incluyó cambios ajenos a la tabla de chat sobre `Usuarios`: revisá cada migración antes de aplicarla.
- 429 por cuota agotada debe llegar al usuario como mensaje claro, sin bloquear la búsqueda normal de itinerarios.
- No envíes al modelo correos, nombres, tickets ni otros datos personales del pasajero.

## Lo que el material no demuestra

Tool calling o *function calling*, *streaming*, límites de uso por usuario, control de concurrencia sobre una misma conversación, pruebas automatizadas del chat y respuestas basadas en datos del sistema. Implementarlos requiere explicar la opción más simple y obtener aprobación del equipo, según `curso.md`.
