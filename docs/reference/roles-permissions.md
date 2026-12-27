---
title: Roles y permisos
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Controllers/**
  - src/Api/API-Berruti/API-Berruti/Services/**
  - src/Api/API-Berruti/API-Berruti/Repositories/**
  - src/Api/API-Berruti/API-Berruti/Program.cs
  - src/Web/Web-App/Web-App/Components/**
  - src/Mobile/src/navigation/visibleTabs.ts
verified: 6422ca7
status: current
---

# Roles y permisos

Hay cuatro roles (`RolIngreso`): `Pasajero`, `Cobrador`, `Administrador` y `Vendedor` (FIN-045-01); cada usuario tiene exactamente uno (`PoliticaSesion.Rol`). El mecanismo del JWT, su vigencia y sus límites de revocación están en [contratos de autenticación](auth-contracts.md). Un cambio de rol cierra las sesiones de la cuenta (decisión de Diego, 2026-12-26): la cuenta tiene que volver a ingresar y toma el rol nuevo.

No hay política global de autorización (`AddAuthorization()` sin opciones): **una ruta sin atributo es pública**. Los permisos salen de los atributos de cada controller; ocultar un enlace o pestaña no autoriza nada.

## Matriz por controller

`Sí` = permitido; `—` = 401 sin sesión, 403 con otro rol.

| Controller | Rutas | Anónimo | Pasajero | Cobrador | Administrador | Vendedor |
|---|---|---|---|---|---|---|
| `AuthenticationController` | `POST /api/autenticacion/ingreso`, `POST …/registro` (`[AllowAnonymous]`) | Sí | Sí | Sí | Sí | Sí |
| `AuthenticationController` | `POST …/salida`, `GET …/identidad` (`[Authorize]`) | — | Sí | Sí | Sí | Sí |
| `AuthenticationController` | `GET …/prueba-pasajero` | — | Sí | — | — | — |
| `AuthenticationController` | `GET …/prueba-cobrador` | — | — | Sí | — | — |
| `AuthenticationController` | `GET …/prueba-administrador` | — | — | — | Sí | — |
| `WeatherForecastController` | `GET /WeatherForecast` (sin atributo) | Sí | Sí | Sí | Sí | Sí |
| `CatalogoController` | `GET /api/catalogo`, `GET /api/catalogo/salidas` | Sí | Sí | Sí | Sí | Sí |
| `ItinerariosController` | `GET /api/itinerarios` | Sí | Sí | Sí | Sí | Sí |
| `ParadasPublicasController` | `GET /api/paradas` | Sí | Sí | Sí | Sí | Sí |
| `AsientosServicioController` | `GET /api/servicios/{servicioId}/asientos` | Sí | Sí | Sí | Sí | Sí |
| `MapaPublicoController` | `GET /api/mapa/viajes` | Sí | Sí | Sí | Sí | Sí |
| `IntentosCompraController` | `POST /api/intentos-compra`, `GET …/{intentoId}` | — | Sí | — | — | — |
| `IntentosPendientesController` | `GET /api/intentos-compra/pendiente` | — | Sí | — | — | — |
| `CotizacionesCompraController` | `GET …/{intentoId}/cotizacion` | — | Sí | — | — | — |
| `PagosController` | `POST …/{intentoId}/pagos`, `GET …/pagos/actual` | — | Sí | — | — | — |
| `ConciliacionesPagoController` | `POST …/{intentoId}/pagos/sincronizar` | — | Sí | — | — | — |
| `CancelacionesIntentoController` | `POST …/{intentoId}/cancelacion` | — | Sí | — | — | — |
| `ComprasController` | `GET /api/compras` | — | Sí | — | — | — |
| `TicketsController` | `GET /api/tickets` | — | Sí | — | — | — |
| `AbonosController` | `GET /api/abonos` | — | Sí | — | — | — |
| `AsistenteController` | `POST /api/asistente/enviar`, `GET …/historial/{conversacionId}` | — | Sí | — | — | — |
| `UbicacionController` | `GET /api/ubicacion/servicios`, `GET …/servicios/{servicioId}` | — | Sí | — | — | — |
| `UbicacionController` | `GET /api/ubicacion/cobrador/servicios`, `POST …/servicios/{servicioId}/posiciones` | — | — | Sí | — | — |
| `ValidacionesTicketController` | `POST /api/validaciones-ticket` | — | — | Sí | — | — |
| `UsuariosController` | `GET /api/administracion/usuarios`, `PUT …/{identificadorPublico}/rol` | — | — | — | Sí | — |
| `AgenciasController` | `GET`, `POST /api/administracion/agencias`; `PUT …/agencias/{agenciaId}`; `PUT /api/administracion/usuarios/{identificadorPublico}/agencia` | — | — | — | Sí | — |
| `MostradorController` | `GET /api/mostrador/agencia` | — | — | — | — | Sí |
| `VentasMostradorController` | `POST /api/mostrador/ventas` | — | — | — | — | Sí |
| `VentasMostradorController` | `GET /api/mostrador/ventas/{ventaId}` | — | — | — | Sí | Sí |
| `AbonosAdministracionController` | `GET /api/administracion/abonos/opciones-itinerario`; `GET`, `POST …/asignaciones`; `POST …/{id}/renovar`, `/suspender`, `/reactivar` | — | — | — | Sí | — |
| `CatalogoAdministracionController` | `GET /api/administracion/catalogo`; `POST`, `PUT`, `DELETE` de `bloques`, `rutas`, `salidas`, `feriados`, `excepciones` | — | — | — | Sí | — |
| `GeneracionServiciosController` | `POST /api/administracion/catalogo/servicios` | — | — | — | Sí | — |
| `ParadasController` | `GET`, `POST /api/administracion/paradas`; `PUT`, `DELETE …/{id}` | — | — | — | Sí | — |
| `TramosController` | Igual sobre `/api/administracion/tramos` | — | — | — | Sí | — |
| `ServiciosController` | Igual sobre `/api/administracion/servicios` | — | — | — | Sí | — |
| `TarifasController` | Igual sobre `/api/administracion/tarifas` | — | — | — | Sí | — |
| `SalidasController` | `GET /api/administracion/salidas`, `GET …/vehiculos`, `PUT …/{salidaId}/vehiculo`, `PUT …/vehiculos/{vehiculoId}/maximo-parados` | — | — | — | Sí | — |

Además, `MapOpenApi` publica `/openapi/v1.json` sin autenticación solo en `Development`.

## Controles de propiedad y estado

Se aplican además del rol. El propietario sale siempre del claim `sub`, nunca de la solicitud.

| Recurso | Regla | Dónde | Si falla |
|---|---|---|---|
| Intento, cotización, pago, cancelación | El intento es del pasajero, que está activo y conserva el rol | `IntentosCompraRepository`, `ConfirmacionesCompraRepository`, `CancelacionesIntentoRepository` | 404 (ajeno); inactivo, ver [errores](errors.md#compra-y-pago) |
| Intento pendiente, compras, tickets | Solo los propios; pasajero activo | `IntentosPendientesRepository`, `ComprasPasajeroRepository`, `TicketsRepository` | 401 |
| Abonos propios | Solo los propios; pasajero activo | `AbonosService.ListarPropiosAsync` | 401 |
| Conversación del asistente | La conversación es del pasajero | `AsistenteService` | 404 |
| Publicar posición | Cobrador activo y asignado al servicio | `UbicacionService.PublicarAsync` | 403 |
| Listar servicios del cobrador | Solo los asignados | `UbicacionService` | 403 si está inactivo |
| Validar ticket o abono | Cobrador activo y asignado; `idValidacion` no usado por otro | `TicketsService.ValidarAsync` | 401, 403, 409 |
| Cambiar rol | No dejar el sistema sin administradores; un cambio real invalida los JWT de la cuenta | `UsuariosAdministracionRepository` | 409; `401` con el JWT anterior |
| Vincular una agencia | Solo una cuenta con rol `Vendedor`; a lo sumo una agencia por vendedor | `AgenciasRepository.VincularAsync`, clave primaria de `vendedor_agencia` | 409 |
| Operar en el mostrador | Vendedor activo, con el rol y una agencia vigentes en la base | `MostradorService.AutorizarAsync` | 403 |
| Vender en el mostrador | Vendedor y agencia releídos en la transacción, con la fila de la cuenta bloqueada | `VentasMostradorRepository.VenderAsync` | 403 |
| Consultar una venta de mostrador | Vendedor de la agencia de la venta, o administrador | `VentasMostradorService.ConsultarAsync` | 404 (otra agencia) |
| Escrituras administrativas auditadas | El actor del token existe en la base (no se comprueba que siga activo ni con rol) | `AuditoriaCatalogoExtensions.ResolverActorAsync`, `AbonosRepository` | 401 |

Sin control de propiedad: `GET /api/ubicacion/servicios[/{servicioId}]` muestra cualquier servicio a cualquier pasajero, y las rutas administrativas no distinguen administradores entre sí.

## Web: páginas por rol

La navegación (`NavMenu.razor`) muestra enlaces según el rol. Las páginas protegidas piden sesión en el componente; el rol lo decide la API.

| Página | Anónimo | Pasajero | Cobrador | Administrador |
|---|---|---|---|---|
| `/`, `/itinerarios`, `/horarios` | Sí | Sí | Sí | Sí |
| `/ingreso`, `/registro` | Sí | Muestran el estado de sesión | Igual | Igual |
| Compra (`CompraItinerario`, dentro de `/itinerarios`) | Pide ingresar | Sí | Rechaza la API | Rechaza la API |
| `/pasajero/compras`, `/pasajero/abonos`, `/pasajero/ubicacion` | Pide ingresar | Sí (con enlace) | Sin enlace; rechaza la API | Sin enlace; rechaza la API |
| `/admin/operativa`, `/admin/catalogo`, `/admin/usuarios`, `/admin/abonos`, `/admin/abonos/asignar` | Pide ingresar | «Acceso no confirmado» | «Acceso no confirmado» | Sí (con enlace) |
| Asistente (flotante) | Visible, invita a ingresar | Sí | Oculto | Oculto |

El cobrador no tiene páginas propias en la Web. Las pantallas de agencias y vendedores están pendientes (FIN-045-01, parte Web): hoy el ingreso Web de una cuenta `Vendedor` muestra «La respuesta del servicio no es válida.» y no abre sesión. `/Error` y `/not-found` son públicas.

## Mobile: pestañas por rol (`visibleTabs.ts`)

| Pestaña | Sin sesión | `pasajero` | `cobrador` | `administrador` |
|---|---|---|---|---|
| Buscar viaje (`index`) | Sí | Sí | — | Sí |
| Ingreso (`ingreso`) | Sí | Sí | Sí | Sí |
| Tickets (`tickets`) | — | Sí | — | — |
| Abonos (`abonos`) | — | Sí | — | — |
| Validar (`validar`) | — | — | Sí | — |
| Compartir ubicación (`compartir`) | — | — | Sí | — |
| Ubicación del servicio (`ubicacion`) | — | Sí | — | — |

El administrador trabaja en la Web. Mobile no contempla el rol `Vendedor`: su ingreso muestra «Respuesta inválida del servidor. Reintentá.» y no abre sesión.

## Hallazgos

- `GET /WeatherForecast` es la plantilla de ASP.NET Core: queda pública en todos los entornos.
- Las tres rutas `prueba-*` son sondas de autorización y también se exponen en producción.
- Cuenta desactivada con un token vigente: las rutas de compra, tickets, abonos, validación, ubicación del cobrador y mostrador vuelven a consultar la base; las administrativas, el asistente y la consulta de ubicación del pasajero confían solo en el claim hasta el vencimiento.
- `DELETE /api/administracion/paradas/{id}` no lee el actor ni audita, a diferencia de la baja de tramos, servicios y tarifas. `PUT …/salidas/{salidaId}/vehiculo` tampoco. Bloques y rutas del catálogo no se auditan (ya indicado en la [API](api.md)).
- [`openapi.json`](openapi.json) no declara esquema de seguridad: no sirve para deducir permisos.

## Preguntas abiertas

- TBD (owner: TBD): ¿deben quitarse `WeatherForecast` y las rutas `prueba-*` del despliegue? La Web usa `prueba-administrador` para confirmar el acceso a sus páginas de administración y `SesionCliente` expone `prueba-pasajero`.
- TBD (owner: TBD): ¿las rutas administrativas deben volver a comprobar en la base que el actor sigue activo y con rol `Administrador`?
