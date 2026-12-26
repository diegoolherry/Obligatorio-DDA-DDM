---
title: Clasificación de datos
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Data/BerrutiDbContext.cs
  - src/Api/API-Berruti/API-Berruti/Models/**
  - src/Api/API-Berruti/API-Berruti/DTOs/**
  - src/Api/API-Berruti/API-Berruti/Security/**
  - src/Api/API-Berruti/API-Berruti/Services/Assistant/**
  - src/Api/API-Berruti/API-Berruti/Services/Operational/MercadoPagoCheckoutClient.cs
  - src/Web/Web-App/Web-App/Services/Authentication/**
  - src/Mobile/src/services/Authentication/**
  - src/Mobile/src/services/Tickets/**
  - src/Mobile/src/context/**
verified: 6422ca7
status: current
---

# Clasificación de datos

Qué datos guarda y mueve el sistema, dónde quedan y quién puede leerlos.

**Las etiquetas son una propuesta** de este documento; el equipo no las aprobó. La retención y la base legal son `TBD (owner: TBD)` salvo donde se indica: el [informe, §6](../../project-report.md#6-ambientes-factibilidad-y-recursos) da la privacidad de cuentas y ubicación por **pendiente**. La demo usa datos ficticios ([guía de Railway](../../how-to/deploy-railway.md)).

| Etiqueta | Criterio propuesto |
| --- | --- |
| Pública | Se puede mostrar sin sesión. |
| Interna | Dato operativo sin persona identificable. |
| Personal | Identifica a una persona o describe su actividad. |
| Restringida | Credenciales, secretos, valores que dan derecho a viajar y pagos. |

## Tablas de MySQL

«Lectura» es quién recibe el dato a través de la API ([roles y permisos](../../reference/roles-permissions.md)). Además, quien tenga acceso a la base o a la plataforma lee todas las columnas: el código no cifra columnas. Quiénes son: `TBD (owner: TBD)`.

### Cuentas, acceso y auditoría

| Tabla y columnas | Etiqueta | Lectura | También viaja o se guarda en |
| --- | --- | --- | --- |
| `usuario.correo` | Personal | Administrador (directorio y abonos) | Ingreso, registro y alta de abonos; memoria del circuito Web (`RegistroPendiente`) |
| `usuario.nombre` | Personal | Ninguna ruta lo devuelve (no se encontró lectura en servicios ni repositorios) | Registro |
| `usuario.contrasena` (hash de `IPasswordHasher<Usuario>`) | Restringida | Nadie; solo `AutenticacionService` | La contraseña legible viaja en ingreso y registro (HTTPS); no se persiste |
| `usuario.identificador_publico` | Personal (seudónimo) | La propia sesión; Administrador | Claim `sub` del JWT, `mensaje_asistente.pasajero_id`, auditoría, caché Mobile (`subject`) |
| `usuario.usuario_id`, `usuario.activo` | Interna | No salen como respuesta | Claves foráneas |
| `rol`, `usuario_rol` | Interna | La propia sesión; Administrador | Claim de rol del JWT y campo `rol` del ingreso |
| `auditoria_administrativa` (actor, fecha, acción, recurso, objetivo, detalle) | Personal | Sin endpoint de lectura en los controllers | Solo la base |

### Compra y pago

| Tabla y columnas | Etiqueta | Lectura | También viaja o se guarda en |
| --- | --- | --- | --- |
| `intento_compra` (`usuario_id`, fechas, `clave_creacion`), `tramo_intento_compra`, `hold_asiento` | Personal (itinerario y asiento de una persona) | El pasajero dueño | Web y Mobile |
| `pago` (`importe_*`, `moneda`, `estado`, fechas) | Restringida (pago) | El pasajero dueño | Web y Mobile |
| `pago.clave_creacion` (`external_reference`), `clave_devolucion`, `orden_proveedor_id` | Restringida (pago) | Solo la API | Mercado Pago |
| `pago.checkout_url` | Restringida (pago) | El pasajero dueño | Web y Mobile; navegador en Mercado Pago |
| `tramo_pago`, `compra`, `compra_servicio` | Personal y pago | El pasajero dueño | Web y Mobile |
| `venta_mostrador` (`vendedor_id`, `agencia_id`, `medio_pago`, `clave_venta`, `huella`) | Personal y pago | Vendedores de la agencia y Administrador (agencia y medio de pago); vendedor, clave y huella no salen | Web |
| `venta_mostrador.nombre_pasajero`, `contacto_pasajero` (texto libre, opcionales) | Personal | Solo vendedores de la agencia de la venta y Administrador (`GET /api/mostrador/ventas/{ventaId}`). No los ve el cobrador ni se imprimen en el ticket (decisión de Diego, 2026-12-26) | Solo la base y esa respuesta; no van a correos ni logs. Retención: `TBD (owner: TBD)` |

El sistema no tiene columnas de tarjeta: el pago se completa en Checkout Pro ([ADR 0003](../adr/0003-mercado-pago-orders-en-test.md)). Los campos están en [datos de compra y pagos](../features/compra-y-pagos/data.md).

### Tickets, abonos y validación

| Tabla y columnas | Etiqueta | Lectura | También viaja o se guarda en |
| --- | --- | --- | --- |
| `ticket.qr_opaco` | Restringida (QR) | El pasajero dueño | Web (SVG en el navegador), Mobile (pantalla y **`AsyncStorage`**), cuerpo de la validación del cobrador |
| `ticket` (`emitido_utc`, `usado_utc`, `validado_por_usuario_id`) | Personal | Dueño (uso); Cobrador (resultado) | Caché Mobile (`usadoUtc`) |
| `abono.qr_opaco` | Restringida (QR) | El pasajero dueño (`GET /api/abonos`) | Web y Mobile; cuerpo de la validación |
| `abono` (saldo, extremos), `asignacion_abonos` (`pasajero_id`, vigencia, suspensión) | Personal | Dueño; Administrador (con `CorreoPasajero`); Cobrador (sin identidad del pasajero) | La búsqueda administrativa lleva el correo en la query string (`correoPasajero`) |
| `validacion_procesada` (`cobrador_id`, `respuesta_json`) | Personal | El mismo cobrador, al reintentar | Solo la base. La respuesta no incluye QR ni pasajero (`ResultadoValidacionTicketDto`). Sin limpieza (`ValidacionProcesadaRegistro`) |

El QR es un valor aleatorio sin datos personales ([ADR 0009](../adr/0009-qr-opaco-y-consumo-atomico.md)). Se guarda legible en la base.

### Ubicación

| Tabla y columnas | Etiqueta | Lectura | También viaja o se guarda en |
| --- | --- | --- | --- |
| `posicion_recibida.latitud`, `longitud`, `recibida_utc` | Personal (posición del teléfono del cobrador) | **Anónimo** para servicios en curso con posición reciente (`GET /api/mapa/viajes`); Pasajero para cualquier servicio | Web y Mobile; mapas del cliente |
| `posicion_recibida.usuario_id`, `cobrador_servicio` | Personal | No salen en las consultas de ubicación | Solo la base |
| `parada.latitud`, `longitud` | Pública | Según la ruta de catálogo | Mapas |

Que el mapa sea público es un pedido de Diego del 2026-12-08 ([backlog, FIN-029](../../tasks.json)).

### Asistente

| Tabla y columnas | Etiqueta | Lectura | También viaja o se guarda en |
| --- | --- | --- | --- |
| `mensaje_asistente.contenido` (texto libre) | Personal | El pasajero dueño (`AsistenteService.HistorialAsync`) | **OpenRouter**: la pregunta y hasta 10 mensajes previos de la conversación |
| `mensaje_asistente` (`pasajero_id`, `conversacion_id`, `rol`, `fecha_utc`) | Personal | El pasajero dueño | No se envían a OpenRouter (`OpenRouterService.ResponderAsync` manda solo rol y contenido) |

El texto libre puede contener cualquier dato que escriba la persona; la API no lo filtra antes de enviarlo.

### Catálogo y operación

| Tablas | Etiqueta |
| --- | --- |
| `parada`, `tramo`, `servicio`, `salida`, `parada_salida`, `tarifa`, `bloque_horario`, `ruta`, `parada_ruta`, `salida_catalogo`, `hora_salida`, `feriado`, `excepcion_calendario` | Pública o interna, según la ruta que la exponga |
| `vehiculo`, `asiento_salida`, `contador_entidad` | Interna |

## Datos fuera de las tablas

| Dato | Etiqueta | Dónde está | Duración en el código |
| --- | --- | --- | --- |
| JWT (`sub`, `jti`, rol, `exp`, emisor, audiencia; firmado, no cifrado) | Restringida | Memoria del circuito Web (`SesionCliente`), memoria de la app (`AuthenticationService`). No usa `SecureStore`, `AsyncStorage` ni cookies | Vence a los 7 días (`ConfiguracionJwt.Vigencia`) |
| Caché de tickets (incluye `qrOpaco`, itinerario y `subject`) | Restringida | `AsyncStorage`, clave `berrutti:passenger-tickets:v1` (`TicketsCache`); sin cifrado en el código | Sin vencimiento; se borra o reemplaza al cambiar la sesión (`notifySessionChanged`) o al guardar otra lista |
| Foto de cámara del cobrador | Personal | No se guarda según el texto del permiso en `app.json` | — |
| `Jwt__Key`, `MercadoPago__AccessToken`, `OpenRouter__ApiKey`, cadena de conexión, `DemoSeed__Contrasena` | Restringida (secreto) | Variables de Railway o `.env` local ignorado por Git ([configuración](../../reference/configuration.md)) | — |

## Terceros

| Destino | Qué recibe desde el sistema | Quién envía |
| --- | --- | --- |
| Mercado Pago | Access token, importe, `external_reference` (GUID), título con paradas y fecha, claves de idempotencia. Ningún nombre ni correo (`CrearOrdenRequest`, `ReglasInicioPago.TituloItem`). Lo que la persona escriba en Checkout Pro queda en Mercado Pago | API |
| OpenRouter y el modelo elegido | Instrucciones, paradas, horarios, tarifas, pregunta e historial | API |
| Proveedores de mapas | Pedidos de teselas o del SDK desde el dispositivo ([contenedores](../architecture/c4-containers.md)) | Web (navegador) y Mobile |
| Railway | Aloja API, Web y MySQL: procesa todo lo anterior ([ADR 0010](../adr/0010-despliegue-en-railway.md)) | — |

## Registros (logs)

- La API silencia `Microsoft.EntityFrameworkCore` (`Program.cs`) y fija `EnableSensitiveDataLogging(false)` (`ConfiguracionAutenticacion`).
- `OpenRouterService` registra solo modelo y motivo del fallo.
- La Web quita los registros de su cliente HTTP (`RemoveAllLoggers` en `Program.cs`).
- > Inferido: los `HttpClient` de la API hacia Mercado Pago y OpenRouter conservan el registro predeterminado de .NET, que en nivel `Information` anota las direcciones de los pedidos (id de orden y `external_reference` en el caso de Mercado Pago), no los encabezados. No se comprobó en ejecución.
- Qué registran el proxy y la plataforma, y por cuánto tiempo: `TBD (owner: TBD)`.

## Hallazgos

- `TicketsCache` no acepta el estado `anulado` (`src/Mobile/src/services/Tickets/TicketsCache.ts:28`), que el contrato sí define (`src/Mobile/src/contracts/tickets.ts:3`). Una lista con un ticket anulado no se guarda. > Inferido: queda la copia anterior, donde ese ticket puede figurar `sinUsar` con su QR. La API igual rechaza su validación.
- No hay en los controllers ninguna ruta para borrar, exportar o desactivar una cuenta, ni para borrar conversaciones.

## Preguntas abiertas

- TBD (owner: TBD): ¿se aprueban las etiquetas propuestas?
- TBD (owner: TBD): retención de cuentas, compras, pagos, posiciones, conversaciones, auditoría y validaciones procesadas.
- TBD (owner: TBD): base legal y aviso de privacidad para cuentas, ubicación del cobrador y texto enviado a OpenRouter.
- TBD (owner: TBD): ¿qué política de retención y uso de datos aplican OpenRouter y los modelos gratuitos configurados?
- TBD (owner: TBD): ¿quién tiene acceso a la base y al proyecto de Railway, y los datos están cifrados en reposo?
