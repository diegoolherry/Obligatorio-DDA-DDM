---
title: Glosario del dominio
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Models/**
  - src/Api/API-Berruti/API-Berruti/Data/BerrutiDbContext.cs
  - src/Api/API-Berruti/API-Berruti/Data/Catalogo/**
  - src/Api/API-Berruti/API-Berruti/Services/**
verified: 6422ca7
status: current
---

# Glosario del dominio

Una línea por término, según el código. El detalle y las reglas viven en el documento enlazado. Las clases y tablas conservan su nombre del código.

## Personas y cuentas

| Término | Significado | Documento |
| --- | --- | --- |
| Visitante anónimo | Persona sin sesión; solo usa las rutas públicas. | [Contexto, actores](../explanation/architecture/c4-context.md#actores) |
| Pasajero | Cuenta con rol `Pasajero`: compra y consulta sus compras, tickets y abonos. | [Roles y permisos](roles-permissions.md#matriz-por-controller) |
| Cobrador | Cuenta con rol `Cobrador`: valida QR y publica la posición de los servicios que tiene asignados. | [Roles y permisos](roles-permissions.md#controles-de-propiedad-y-estado) |
| Administrador | Cuenta con rol `Administrador`: administra catálogo, operativa, abonos y roles. | [Roles y permisos](roles-permissions.md#matriz-por-controller) |
| Identificador público | Valor aleatorio de 43 caracteres que identifica a un usuario hacia afuera (claim `sub`); no es `usuario_id`. | [Datos de cuentas](../explanation/features/cuentas-y-acceso/data.md#diccionario-de-datos) |
| Contador de entidad | Fila de `contador_entidad` con el último número entregado para un prefijo (`US-`, `IC-`, etc.). | [Contadores](../explanation/features/cuentas-y-acceso/data.md#contadores) |
| Auditoría administrativa | Registro de actor, fecha, acción y recurso de una escritura administrativa; no cubre todas. | [Flujo de auditoría](../explanation/features/cuentas-y-acceso/flows.md#auditoría-de-catálogo-y-abonos) |

## Catálogo y oferta

| Término | Significado | Documento |
| --- | --- | --- |
| Parada | Punto con nombre y coordenadas que sirve de origen o destino. | [Oferta operativa](../explanation/features/catalogo/data.md#oferta-operativa) |
| Tramo | Par dirigido de paradas distintas (origen, destino), sin fecha. | [Oferta operativa](../explanation/features/catalogo/data.md#oferta-operativa) |
| Servicio | Unidad que se vende (`Servicio`): un tramo con fecha y hora de salida y de llegada. | [Tres «salidas» distintas](../explanation/features/catalogo/README.md#tres-salidas-distintas) |
| Bloque horario | Conjunto de rutas publicadas por una empresa, con su vigencia (`bloque_horario`). | [Horario publicado](../explanation/features/catalogo/data.md#horario-publicado) |
| Ruta | Secuencia dirigida de paradas dentro de un bloque horario. | [Horario publicado](../explanation/features/catalogo/data.md#horario-publicado) |
| Salida de catálogo | Horario recurrente de una ruta para un tipo de día (`SalidaCatalogo`), sin fecha ni asientos. | [Tres «salidas» distintas](../explanation/features/catalogo/README.md#tres-salidas-distintas) |
| Salida operativa | Un ómnibus en una fecha (`Salida`, `SA-`), con vehículo, paradas y asientos. | [Tres «salidas» distintas](../explanation/features/catalogo/README.md#tres-salidas-distintas) |
| `Servicio.Salida` | Fecha y hora local de partida del servicio; no referencia a la salida operativa, que es `Servicio.SalidaId`. | [Tres «salidas» distintas](../explanation/features/catalogo/README.md#tres-salidas-distintas) |
| Salida compartida | Salida publicada que es el mismo ómnibus que otra (la portadora) según la lista `SalidasCompartidas`; no genera salida operativa propia cuando la portadora corre ese día. | [Generación](../explanation/features/catalogo/flows.md#generar-servicios-fechados) |
| Excepción de calendario | Rango de fechas, de un bloque o de todos, marcado `SinServicio` o `ConsultarAgencia`. | [Estado del día](../explanation/features/catalogo/states.md#estado-del-día-estadodia) |
| Tarifa estimada | Precio calculado al generar, no confirmado (`tarifa.estimada`); editarlo lo confirma. | [Tarifa estimada](../explanation/features/catalogo/states.md#tarifa-estimada) |
| Baja lógica | Bloques, rutas y salidas de catálogo se marcan con `activo = 0` en lugar de borrarse. | [ADR 0004](../explanation/adr/0004-baja-logica-del-catalogo.md) |

## Compra

| Término | Significado | Documento |
| --- | --- | --- |
| Itinerario | Un servicio directo o dos con un transbordo, armado por la búsqueda; no tiene tabla propia. | [Compra y pagos](../explanation/features/compra-y-pagos/README.md#componentes-c4-nivel-3) |
| Intento de compra | Registro durable (`IC-`) de lo que un pasajero quiere comprar; agrupa sus pagos y admite a lo sumo una compra. | [Estados](../explanation/features/compra-y-pagos/states.md#intento-de-compra-y-hold) |
| Hold | Retención de un asiento en un intervalo de una salida hasta `hold_vence_utc`; no se renueva. | [Estados](../explanation/features/compra-y-pagos/states.md#intento-de-compra-y-hold) |
| Cotización | Precio vigente recalculado para un intento; consultarla no lo guarda ni renueva el hold. | [Compra y pagos](../explanation/features/compra-y-pagos/README.md#componentes-c4-nivel-3) |
| Huella de cotización | SHA-256 de intento, vencimiento y precios que el pasajero devuelve al aceptar; no firma ni autoriza. | [Reglas de dinero](../explanation/features/compra-y-pagos/data.md#reglas-de-dinero) |
| Clave de creación | GUID de idempotencia: la del intento la envía el cliente; la del pago es `external_reference` ante el proveedor. | [Datos de compra](../explanation/features/compra-y-pagos/data.md#diccionario) |
| Orden (del proveedor) | Orden de Mercado Pago asociada a un pago (`orden_proveedor_id`). | [Estados del pago](../explanation/features/compra-y-pagos/states.md#pago) |
| `orden` (posición) | Número desde 1 de un tramo dentro del intento o de una parada dentro de una ruta o salida. | [`tramo_intento_compra`](../explanation/features/compra-y-pagos/data.md#tramo_intento_compra-pk-intento_id-orden) |
| Conciliación | Leer la orden en el proveedor y aplicar el resultado al pago, al sincronizar o cancelar. | [Estados del pago](../explanation/features/compra-y-pagos/states.md#pago) |
| Compra | Confirmación (`CO-`) de un intento pagado a tiempo y con lugar. | [Datos de compra](../explanation/features/compra-y-pagos/data.md#compra) |
| Devolución pendiente | Estado `DevolucionPendiente`: corresponde devolver y el proveedor todavía no lo confirmó. | [Estados del pago](../explanation/features/compra-y-pagos/states.md#pago) |

## Tickets y abonos

| Término | Significado | Documento |
| --- | --- | --- |
| Ticket | Derecho de un solo uso (`TI-`) por cada tramo comprado. | [Datos de tickets](../explanation/features/tickets-y-validacion/data.md#diccionario) |
| QR opaco | Valor aleatorio único que es todo el contenido del QR; no lleva datos ni estado. | [ADR 0009](../explanation/adr/0009-qr-opaco-y-consumo-atomico.md) |
| Validación | Pedido del cobrador que consume un ticket o descuenta un viaje de un abono, o informa por qué no. | [Resultados](../explanation/features/tickets-y-validacion/states.md#resultados-de-validación-no-son-estados) |
| `idValidacion` | UUID del cliente que hace idempotente una validación: repetirlo devuelve la misma respuesta. | [`validacion_procesada`](../explanation/features/abonos/data.md#validacion_procesada) |
| Abono | Saldo de viajes de un mes para un par de paradas, en ambos sentidos. | [Datos de abonos](../explanation/features/abonos/data.md#abono) |
| Conjunto de abonos | Abonos asignados juntos a un pasajero, uno por tramo del itinerario (`asignacion_abonos`). | [Estados del conjunto](../explanation/features/abonos/states.md#conjunto-de-abonos) |
| Renovación | Alta de un conjunto nuevo para el mismo itinerario que reemplaza al vigente. | [Estados del conjunto](../explanation/features/abonos/states.md#conjunto-de-abonos) |

## Ubicación

| Término | Significado | Documento |
| --- | --- | --- |
| Asignación de cobrador | Par cobrador–servicio (`cobrador_servicio`) que habilita publicar posición y validar. | [Datos de ubicación](../explanation/features/ubicacion/data.md#datos-de-ubicación) |
| Posición recibida | Latitud y longitud publicadas por un cobrador, con la hora del servidor. | [Datos de ubicación](../explanation/features/ubicacion/data.md#datos-de-ubicación) |
| Posición desactualizada | Última posición más antigua que `Ubicacion:UmbralDesactualizacionSegundos`; con ella no se estima la llegada. | [Estado de demora](../explanation/features/ubicacion/states.md#estado-de-demora-estadodemora) |

## Asistente

| Término | Significado | Documento |
| --- | --- | --- |
| Conversación | Mensajes de un pasajero agrupados por un `conversacion_id` que genera el cliente; no tiene tabla propia. | [Datos del asistente](../explanation/features/asistente/data.md#modelo-de-datos) |
| Marca `VIAJE` | Texto `[[VIAJE origen destino fecha hora]]` con el que el modelo propone un viaje; se retira de la respuesta. | [Verificación](../explanation/features/asistente/flows.md#qué-se-verifica-de-la-respuesta) |
| Sugerencia de viaje | Tarjeta que la API arma solo si el viaje existe en la búsqueda real; no se guarda. | [Verificación](../explanation/features/asistente/flows.md#qué-se-verifica-de-la-respuesta) |
