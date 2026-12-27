---
title: Catálogo de rechazos de la API
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Controllers/**
  - src/Api/API-Berruti/API-Berruti/Services/**
  - src/Api/API-Berruti/API-Berruti/Repositories/**/*Excep*.cs
  - src/Api/API-Berruti/API-Berruti/Security/**
  - src/Web/Web-App/Web-App/Services/**
  - src/Mobile/src/services/**
verified: 6422ca7
status: current
---

# Errores de la API

Rechazos que devuelve la API, agrupados por área. Cuerpos, mensajes exactos y condiciones de cada ruta están en la [referencia de la API](api.md); quién puede llamar qué, en [roles y permisos](roles-permissions.md).

## Cómo leerlo

- **Cuerpo:** la mayoría devuelve un texto plano o nada. Solo autenticación y el límite HTTPS usan `{ codigo, mensaje }`; el asistente usa `{ mensaje }`. La validación de modelos de `[ApiController]` devuelve `ProblemDetails`.
- **Reintentar:** «sí» si repetir la misma solicitud puede funcionar; «corregir» si antes hay que cambiar datos o estado; «verificar» si no se sabe si se aplicó.
- **Qué ve el usuario:** solo textos confirmados en los clientes. «—» significa que no se confirmó ninguno.

## Comunes

| Rechazo | HTTP | Causa | Qué ve el usuario | Reintentar |
|---|---|---|---|---|
| `httpsRequerido` (`LimiteAutenticacion`) | 400 | Pedido por HTTP a `/api/autenticacion` o con `Bearer` | — | corregir |
| Challenge `Bearer` (sin cuerpo) | 401 | Token ausente, inválido o vencido | Web: «La sesión venció o no es válida. Ingresá nuevamente.» y descarta la sesión. Mobile: «La sesión no es válida o venció. Ingresá nuevamente.» | corregir (ingresar) |
| Rol insuficiente (sin cuerpo) | 403 | `[Authorize(Roles = …)]` | Web: «La API denegó el acceso de administrador.» o «… a esta operación.» | no |
| Modelo inválido | 400 | Anotaciones de los DTO | Web y Mobile validan y muestran textos propios en ingreso y registro | corregir |
| `ActorAdministrativoInexistenteException` | 401 | El administrador del token ya no existe | Como el 401 | no |

### Errores no previstos (500)

| Situación | Respuesta |
|---|---|
| El controller tiene `catch (Exception)` | `500` «Error interno del servidor» |
| Excepción sin atrapar en un pedido con `Bearer` o a `/api/autenticacion` | `500` `autenticacionNoDisponible`: «La autenticación no está disponible. Intentá nuevamente.», aunque la causa no sea la autenticación |
| Excepción sin atrapar en un pedido anónimo | `500` de ASP.NET Core |

Casos leídos en el código que terminan en la segunda fila: falta configuración de [Mercado Pago](configuration.md#mercado-pago-mercadopago-parametrosmercadopago) o la conexión es inválida al crear el servicio. Con 5xx, una escritura puede haberse aplicado: Web (`AbonosCliente`) avisa «No se recibió una respuesta confirmada del sistema. No sabemos si el cambio se aplicó.»

## Autenticación

| Código | HTTP | Causa | Qué ve el usuario | Reintentar |
|---|---|---|---|---|
| `ingresoRechazado` | 401 | Correo inexistente, cuenta inactiva o contraseña incorrecta (mismo rechazo) | «No se pudo ingresar con las credenciales proporcionadas.» | corregir |
| `correoRegistrado` | 409 | Ya hay una cuenta con ese correo | «Ya existe una cuenta con ese correo.» (Web `Registro.razor`; Mobile lo reconoce por el código) | corregir |
| `autenticacionNoDisponible` | 500 | Falla interna (p. ej., base o rol `Pasajero` faltante) | Web: «El servicio no está disponible. Reintente más tarde.» Mobile: «La API no está disponible. Reintentá.» | sí |

## Compra y pago

| Excepción | HTTP | Causa | Qué ve el usuario | Reintentar |
|---|---|---|---|---|
| `ArgumentException` | 400 | Solicitud, itinerario o huella inválidos; servicio que no admite elegir asiento | Mobile (crear intento): «Uno de los servicios no admite elegir asiento. Dejá que el servidor lo asigne.» | corregir |
| `KeyNotFoundException` | 404 | Intento, pago o servicio inexistente o ajeno | Web (cancelar): «No se encontró la compra. Volvé a los itinerarios.» | no |
| `UnauthorizedAccessException` (conciliación) | 404 | Pasajero inactivo o sin rol en la base | — | no |
| `UnauthorizedAccessException` (cancelación, pendiente) | 401 | Igual | Como el 401 | no |
| `UnauthorizedAccessException` (intento, cotización, pagos) | 500 | Igual, sin `catch` específico: ver [Hallazgos](#hallazgos) | Mensaje genérico | no |
| `AsientoSolicitadoNoDisponibleException` / `AsientoNoDisponibleException` | 409 | Asiento ocupado o inexistente; sin asiento ni lugar parado; capacidad agotada en un viaje sin asientos numerados | Mobile: «El asiento elegido ya no está disponible o cambió la configuración del vehículo…» | corregir |
| `ClaveCreacionReutilizadaException` | 409 | `claveCreacion` usada con otro itinerario, asiento o aceptación de parados | Mobile: el mismo texto de la fila anterior | corregir |
| `ParadosSinAceptarException` (`requiereViajarParado`, Web y mostrador) | 409 (con `tramos`) | No quedan asientos, hay lugar parado y no se envió `aceptaParados` (FIN-048) | La API envía «No quedan asientos de … a …: se viaja parado. Para continuar hay que aceptarlo.» Un APK anterior muestra su texto de asiento no disponible | corregir (aceptar) |
| `CotizacionModificadaException` | 409 (cuerpo: cotización) | El precio cambió | Web: «El precio cambió. Revisá y aceptá nuevamente la cotización vigente.» | corregir (aceptar) |
| `CotizacionNoDisponibleException` | 409 | Hold vencido o selección no disponible | Mobile: «El intento venció o la selección ya no está disponible. El hold original no se extiende.» | corregir |
| `ServicioYaSalioException` en la compra web | 400 al crear el intento; 409 al cotizar o iniciar el pago | El servicio ya salió (hora de Uruguay) | La API envía «El servicio ya salió; no se puede comprar.» Web y Mobile reconocen exactamente ese texto y muestran «Este servicio ya salió y no se puede comprar. Buscá otro viaje.», con «Buscar otro viaje» o, si ya hay un intento, «Cancelar compra y buscar otro viaje». Muestran el mismo aviso, con cancelar y verificar y sin checkout ni reintentos, cuando un pago llega con `servicioSalido: true` (respuesta correcta, no un error) | no |
| `ServicioSinPlanoAsientosException` | 409 | Servicio sin plano de asientos | Mobile: «El servicio no tiene un plano de asientos.» | no |
| `CancelacionIntentoNoPermitidaException` | 409 | Compra confirmada, pago aprobado o en curso | Web: el motivo de la API. Mobile: «No se puede cancelar porque el pago puede estar en proceso…» | no |
| `CancelacionIntentoNoVerificadaException` | 502 | Mercado Pago no confirmó la cancelación | Web: «No se pudo confirmar la cancelación con Mercado Pago. Reintentá.» | sí |
| Pago `Desconocido` | 202 | Resultado ambiguo del proveedor (no es un rechazo) | Mobile: «El inicio del pago quedó pendiente. Verifique el estado de este mismo intento.» | verificar (sincronizar) |
| `FalloPreEnvioProveedorException` | 500 | Verificación previa falló; no se creó la orden | Mensaje genérico | sí, dentro del hold |

`GET /api/intentos-compra/pendiente` no rechaza cuando no hay intento (incluido `KeyNotFoundException`): responde `204`.

## Tickets, abonos y ubicación

| Excepción | HTTP | Causa | Qué ve el usuario | Reintentar |
|---|---|---|---|---|
| `CobradorNoAsignadoException` | 403 | El cobrador valida un servicio no asignado | Mobile: «No podés validar en este tramo: el servicio no está asignado a tu cuenta de cobrador. El ticket no se validó.» | no |
| `IdValidacionInvalidaException` / `ArgumentException` | 400 | `idValidacion` no es UUID; falta código o servicio | Mobile: «La API rechazó la validación: falta el código o el tramo.» | corregir |
| `ValidacionDeOtroCobradorException` | 409 | `idValidacion` ya usado por otro cobrador | — | no |
| `UnauthorizedAccessException` (tickets, abonos, compras, validación) | 401 | Cuenta inactiva o sin el rol en la base | Como el 401 | no |
| `AbonoConflictoException` | 409 | Duplicado, reemplazado, suspendido o escritura concurrente | Web: el motivo de la API | corregir |
| `ArgumentException` / `KeyNotFoundException` (abonos) | 400 / 404 | Datos o mes inválidos; pasajero, conjunto o itinerario inexistente | Web: motivo de la API (400) o texto propio (404) | corregir |
| `KeyNotFoundException` (ubicación) | 404 | Servicio inexistente | Web y Mobile: «El servicio ya no existe. Actualizá la lista.» | no |
| `UnauthorizedAccessException` (ubicación) | 403 | Cobrador inactivo o no asignado al servicio | Mobile: «Tu cuenta no tiene permiso para esta operación o no está asignada a este servicio.» | no |
| `ArgumentException` (ubicación) | 400 | Coordenada o paginación inválida | Web: «La página pedida no es válida. Volvé a la primera página.» | corregir |

Los resultados de validación de QR (`yaUtilizado`, `vencido`, etc.) son respuestas `200`, no errores.

## Catálogo, administración y búsqueda

| Excepción | HTTP | Causa | Qué ve el usuario | Reintentar |
|---|---|---|---|---|
| `ArgumentException` | 400 | Datos, fecha o rango inválidos | Web: motivo de la API | corregir |
| `KeyNotFoundException` | 404 | Parada, tramo, servicio, tarifa, salida o elemento inexistente | Web (catálogo): «El elemento no existe o ya fue dado de baja.» | no |
| `CatalogoConflictoException` | 409 | La operación choca con datos activos | Web: motivo de la API | corregir |
| `CatalogoConcurrenteException`, `CatalogoEscrituraConcurrenteException` | 409 | Escritura simultánea | Web: motivo de la API | sí |
| `GeneracionNoPosibleException`, `ContadorSalidasException` | 409 | Ruta sin vehículo; contador insuficiente | Web: motivo de la API | corregir |
| `GeneracionConcurrenteException` | 409 | Otra generación guardó lo mismo | Web: motivo de la API | sí (no duplica) |
| `VehiculoIncompatibleException`, `ConfiguracionAsientosException`, `DbException` (salidas) | 409 | Vehículo incompatible o bloqueo | Web: motivo de la API | según el motivo |
| `DbUpdateException` (parada, tramo, servicio) | 409 | Restricción referencial o escritura en uso | Web: motivo de la API | corregir |
| `UltimoAdministradorException` (`ultimoAdministrador`) | 409 | Quedaría sin administradores | La API envía «No se puede dejar el sistema sin administradores.» | no |
| `RolNoDisponibleException` | 409 (sin cuerpo) | Rol inexistente | — | no |
| `AsignacionRolConcurrenteException` | 409 | Cambio simultáneo de rol | La API envía «La asignación cambió durante otra operación. Recargá y volvé a intentar.» | sí |
| `AgenciaNombreRepetidoException` (`agenciaNombreRepetido`) | 409 | Otra agencia usa ese nombre | La API envía «Ya existe una agencia con ese nombre.» | corregir |
| `CuentaNoVendedoraException` (`cuentaNoVendedora`) | 409 | Vincular una cuenta sin rol `Vendedor` | La API envía «La cuenta no tiene el rol Vendedor.» | corregir |
| `CatalogoEscrituraConcurrenteException`, `AsignacionRolConcurrenteException` en agencias (`cambioConcurrente`) | 409 | Escritura simultánea | La API envía «Los datos cambiaron durante otra operación. Recargá y volvé a intentar.» | sí |
| `VendedorNoAutorizadoException` (`vendedorNoAutorizado`) | 403 | Mostrador: cuenta inactiva o que ya no es vendedora | La API envía «La cuenta no puede operar en el mostrador.» | no |
| `VendedorNoAutorizadoException` (`vendedorSinAgencia`) | 403 | Mostrador: vendedor sin agencia | La API envía «La cuenta no tiene una agencia asignada. Pedísela al administrador.» | no |
| `ImporteCambiadoException` (`importeCambiado`) | 409 (con `importeActual`) | Venta de mostrador: la tarifa ya no suma el importe esperado | La API envía «El importe cambió. Confirmá el importe nuevo antes de cobrar.» | corregir (aceptar) |
| `ServicioYaSalioException` (`servicioYaSalio`) | 409 | Venta de mostrador de un servicio que ya salió | La API envía «El servicio ya salió; no se puede vender.» | no |
| `ClaveVentaReutilizadaException` (`claveReutilizada`) | 409 | `claveVenta` usada con otro contenido | La API envía «La clave de la venta ya se usó con otro contenido.» | corregir |
| `AsientoNoDisponibleException` en mostrador (`asientoNoDisponible`) | 409 | Asiento ocupado o sin lugar | La API envía «No queda el asiento pedido para ese viaje.» | corregir |
| `VentaConcurrenteException` (`ventaConcurrente`) | 409 | Interbloqueo o espera vencida en la base, o servicio editado o borrado mientras se vendía | La API envía «Otra operación estaba usando los mismos datos. Reintentá con la misma clave.» | sí |

## Asistente

| Excepción | HTTP | Causa | Qué ve el usuario | Reintentar |
|---|---|---|---|---|
| `ArgumentException` | 400 | Pregunta o conversación inválida | — | corregir |
| `KeyNotFoundException` | 404 | Conversación ajena o inexistente | Web: «No pudimos retomar esa conversación. Empezamos un chat nuevo…» | sí (chat nuevo) |
| `AsistenteNoDisponibleException` | 502 | Proveedor caído, cuota, tiempo agotado o sin clave | «El asistente no está disponible en este momento. Probá más tarde o usá Buscar itinerario.» | sí |

## Hallazgos

- `IntentosCompraController`, `CotizacionesCompraController` y `PagosController` no atrapan `UnauthorizedAccessException` (la lanza `IntentosCompraRepository` para un pasajero inactivo): cae en `catch (Exception)` y responde 500, no 401. `ConciliacionesPagoController` responde 404 y `UbicacionController` 403 para el mismo tipo de causa. > Inferido de la lectura de la cadena de llamadas; no se ejecutó.
- `Crear` de `ParadasController`, `TramosController`, `ServiciosController` y `TarifasController` no atrapa `CatalogoEscrituraConcurrenteException`: un conflicto de concurrencia en el alta termina en 500 `autenticacionNoDisponible`, mientras la modificación responde 409.
- `LimiteAutenticacion` etiqueta como error de autenticación cualquier excepción sin atrapar de un pedido autenticado.

## Preguntas abiertas

- TBD (owner: TBD): ¿se quiere un formato de error único con `codigo` para todas las rutas?
