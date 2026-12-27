# Obligatorio Berruti — Modelo conceptual del MVP y persistencia candidata

**Estado: base conceptual evolutiva aprobada por Diego y Enzo, según lo informado por el usuario; no esquema físico aprobado.** Se registra esa aprobación humana reportada, sin atribuir al agente la revisión de ninguno de ellos ni inventar una fecha de revisión. Primero se representan conceptos y reglas del dominio en UML; luego una posible persistencia MySQL en ER. La aprobación admite cambios futuros; las cardinalidades y restricciones marcadas **propuesta** no autorizan por sí solas políticas comerciales ni contratos DTO definitivos. Fuentes: [MVP](mvp.md), [requisitos](../reference/requirements.md), [historias](../reference/user-stories.md) y [backlog](../tasks.json). No se encontró consigna oficial; contrastar este borrador con ella antes de implementar.

## 1. Dominio (UML)

Un itinerario es una selección ordenada de servicios, no necesariamente una entidad durable. Un tramo representa el par de paradas de un segmento; el «orden dentro de una ruta» del inventario preliminar del MVP §8 es provisional: la pertenencia y el orden en una ruta requieren definición posterior. La instancia fechada que se valida es el servicio. El abono habilita un par de paradas en ambos sentidos (RN-13), no necesariamente una única dirección de servicio.

```mermaid
classDiagram
  class Usuario {
    identidad
    estado
    rol
  }
  class Parada {
    nombre
  }
  class Tramo {
    origen
    destino
  }
  class Servicio {
    fechaHorario
    capacidad
    requiereAsiento
  }
  class Tarifa {
    precio
    vigencia
  }
  class Itinerario {
    serviciosOrdenados
    precioTotal
  }
  class IntentoCompra {
    identidadDurable
  }
  class Compra {
    importePagado
    fecha
  }
  class Pago {
    estadoDominio
    referenciaExterna
    importe
    fecha
  }
  class Ticket {
    qrOpaco
    estado
    asientoOpcional
  }
  class AsignacionAbonos {
    periodo
    unidadesIniciales
  }
  class Abono {
    parParadas
    saldo
    vigencia
    qrOpaco
  }
  class Validacion {
    resultado
    fecha
    saldoResultanteOpcional
  }
  class Dispositivo {
    autorizado
  }
  class PosicionRecibida {
    coordenadas
    recibidaEn
  }
  class ConfiguracionUbicacion {
    periodicidad
    umbral
    referencias
  }
  class CambioAdministrativo {
    accion
    fecha
  }
  Parada "1" <-- "0..*" Tramo : origen/destino
  Tramo "1" <-- "0..*" Servicio : cubre
  Tramo "0..*" --> "0..*" Tarifa : aplicabilidad por decidir
  Itinerario "0..*" --> "1..*" Servicio : seleccion ordenada
  Usuario "1" <-- "0..*" Compra : pasajero
  Usuario "1" <-- "0..*" IntentoCompra : pasajero
  IntentoCompra "1" --> "0..*" Pago : conserva intentos
  IntentoCompra "1" --> "0..1" Compra : confirmacion idempotente
  Compra "0..*" --> "1" Itinerario : seleccion comprada ordenada
  Compra "1" --> "1..*" Ticket : aprobacion y disponibilidad
  Servicio "1" <-- "0..*" Ticket : viaje
  Usuario "1" <-- "0..*" AsignacionAbonos : pasajero
  AsignacionAbonos "1" o-- "2" Abono : demo
  Usuario "1" <-- "0..*" Validacion : cobrador
  Servicio "1" <-- "0..*" Validacion : contexto
  Ticket "0..1" <-- "0..*" Validacion : intento
  Abono "0..1" <-- "0..*" Validacion : intento
  Dispositivo "1" <-- "0..*" PosicionRecibida : publica
  Servicio "1" <-- "0..*" PosicionRecibida : recibe
  ConfiguracionUbicacion ..> Servicio : parametros demo
  Usuario "1" <-- "0..*" CambioAdministrativo : actor
```

Las asociaciones del diagrama expresan intención conceptual, no un esquema físico aprobado: un servicio puede aparecer en múltiples selecciones de itinerario; cada selección contiene uno o más servicios ordenados. Compra enlaza la selección comprada mediante el concepto existente Itinerario; el camino Compra → Ticket → Servicio identifica los servicios adquiridos, pero no expresa por sí solo su orden. La asociación con Itinerario expresa ese orden conceptual, no una tabla permanente ni una nueva entidad. Cada ticket emitido pertenece a exactamente una compra confirmada; la generación de todos los tickets ocurre junto con ella. El intento durable de compra agrupa y conserva los intentos de pago, aunque no llegue a existir compra confirmada. El acuerdo conceptual del usuario admite a lo sumo una compra confirmada por intento durable; no define su representación física ni la retención temporal de los registros. Cada validación resuelta refiere **exactamente un** ticket o abono si el QR existe; un QR desconocido no refiere ninguno. Un ticket admite muchos intentos, pero a lo sumo uno exitoso.

## 2. Persistencia candidata (ER MySQL)

> **Superado (esquema):** el esquema físico ya está implementado y difiere de este ER candidato; por ejemplo, no existen las tablas `validacion`, `dispositivo`, `dispositivo_servicio`, `configuracion_ubicacion` ni `cambio_administrativo`. Ver los datos por funcionalidad: [cuentas y acceso](features/cuentas-y-acceso/data.md), [catálogo](features/catalogo/data.md), [compra y pagos](features/compra-y-pagos/data.md), [tickets](features/tickets-y-validacion/data.md), [abonos](features/abonos/data.md) y [ubicación](features/ubicacion/data.md). El texto siguiente se conserva como registro del diseño.

La implementación actual de MVP-004 ya persiste `Pago` asociado al intento y conserva sus estados y clave de creación; este ER sigue siendo una propuesta conceptual y no representa ese esquema físico implementado. El inicio HTTP de checkout no confirma compra ni genera tickets: verificación, disponibilidad y emisión siguen siendo pasos posteriores.

Los nombres y campos siguientes son **propuesta técnica**, no migración. `itinerario` se materializaría al comprar mediante `compra_servicio` (orden y precio congelado); la búsqueda puede construir itinerarios sin guardarlos. El ER representa únicamente compras confirmadas tras aprobación verificada, disponibilidad confirmada y hold vigente: cada `compra_servicio` tiene exactamente un ticket emitido. El ER omite la relación física de pagos; el UML expresa ese vínculo conceptual, mientras que la implementación actual de MVP-004 sí conserva registros `Pago` ligados al intento. En el diagrama, las patas opcionales y las claves foráneas nulas de validaciones se explican abajo.

```mermaid
erDiagram
  usuario ||--o| usuario_rol : posee
  rol ||--o{ usuario_rol : asignado
  parada ||--o{ tramo : origen
  parada ||--o{ tramo : destino
  tramo ||--o{ servicio : programado
  tramo ||--o{ tarifa : cotiza
  usuario ||--o{ compra : realiza
  compra ||--|{ compra_servicio : ordena
  servicio ||--o{ compra_servicio : integra
  compra_servicio ||--|| ticket : emite
  usuario ||--o{ asignacion_abonos : recibe
  asignacion_abonos ||--|{ abono : agrupa
  parada ||--o{ abono : extremo_a
  parada ||--o{ abono : extremo_b
  usuario ||--o{ validacion : cobra
  servicio ||--o{ validacion : contexto
  ticket o|--o{ validacion : intento
  abono o|--o{ validacion : intento
  dispositivo ||--o{ dispositivo_servicio : autorizado
  servicio ||--o{ dispositivo_servicio : asociado
  dispositivo_servicio ||--o{ posicion_recibida : publica
  usuario ||--o{ cambio_administrativo : registra
```

`configuracion_ubicacion` es una configuración académica versionable por vigencia, no una fuente de posiciones; no se dibuja relación obligatoria con cada servicio hasta decidir el alcance de parámetros. Una publicación aceptada siempre conserva su asociación dispositivo/servicio y recepción; intentos rechazados no crean `posicion_recibida`.

**Implementación de MVP-009 (decisión de Diego, 2026-11-10):** el dispositivo embarcado es el celular del cobrador, identificado por su sesión de rol `Cobrador`. Por eso `dispositivo` y `dispositivo_servicio` se implementan como `cobrador_servicio` (PK `usuario_id` + `servicio_id`, sembrada por el reinicio local), y `posicion_recibida` referencia esa asociación con `latitud`/`longitud` `decimal(9,6)` y `recibida_utc`. `configuracion_ubicacion` no se persiste: los parámetros viven en la sección `Ubicacion` de `appsettings.json` de la API. Las claves de las tablas nuevas siguen el GUID de las entidades operativas, no los prefijos `DI-`/`PR-`/`DS-`. Contrato: [API de ubicación](../reference/api.md#ubicación-de-demostración-mvp-009).

**Corte preparado de MVP-004 (secuencia por salida):** `parada_salida` conserva cada ocurrencia de una parada con PK (`salida_id`, `orden`); una misma `ParadaId` puede repetirse en distintos órdenes. `servicio` mantiene `salida_id` opcional y agrega `orden_embarque`/`orden_desembarque` opcionales, ambos nulos para filas legadas sin límites. Cuando se informan, ambos deben estar presentes, requerir una salida y cumplir embarque < desembarque; sus FK compuestas restringen ambos extremos a ocurrencias de esa misma salida con borrado `RESTRICT`. Para `SA-1`, el segundo servicio demo usa `[1,2)` (Radial–Colonia); el primer servicio sin asiento no cambia. Estas FK no prueban que las ocurrencias correspondan a los extremos de `Tramo`, ni disponibilidad u ocupación. El corte backend preparado añade servicio de creación/consulta de intentos, snapshots de la cotización ofrecida, asignación de asiento y holds por intervalo con transacción READ COMMITTED y bloqueo ordenado de filas `salida`. Tras los locks, la lógica compara cada servicio asignado con su `salida_id` inicial y exige que la fecha local `Servicio.Salida` coincida con `Salida.Fecha` leída en la misma consulta de lock; remapeos o fechas inconsistentes fallan antes de asignar IC o persistir. La validación de límites entre `Tramo` y ocurrencias `ParadaSalida` es lógica de aplicación. `IntentosCompraHold` y su SQL se generaron offline y no se aplicaron a una base; su `Down` rechaza la reversión automática antes de emitir operaciones para evitar borrar/reutilizar identidades `IC-`. Las pruebas fake/de metadatos no acreditan enforcement ni bloqueo concurrente en MySQL. La consulta `GET /api/intentos-compra/{intentoId}/cotizacion` usa el servicio de cotizacion para recotizar la secuencia original contra la tarifa vigente para la fecha local, conserva los horarios y la politica de asiento, y no persiste ni renueva el hold. Ante cualquier cambio de precio, el pasajero debe aceptar la oferta antes de un futuro checkout. Su huella SHA-256 liga intento, expiracion y precios actuales para comparar esa aceptacion despues; no firma datos ni autoriza pagos. Las pruebas directas no acreditan MySQL, checkout ni confirmacion de tickets.

> **Superado:** el checkout ya existe (`PagosController`) y exige la huella aceptada. Ver [compra y pagos](features/compra-y-pagos/README.md).

### Estado actual del esquema de MVP-004

**Actualización del corte de persistencia (2026-11-16):** el esquema de intentos de pago, compra y ticket ya está modelado en EF Core y preparado en `PagosComprasTickets` más `scripts/database/20261117020122_PagosComprasTickets.sql`; esa migración se generó offline y no se aplicó a MySQL. Esta actualización reemplaza las menciones anteriores de esta sección que dejaban las tablas físicas de Pago, Compra o Ticket pendientes. `pago` conserva el estado observado, importes y claves de idempotencia; `tramo_pago` congela el precio aceptado por cada intento de pago. Sus claves compuestas hacen que cada cotización por tramo pertenezca al mismo intento y pago. `compra` limita a una compra por intento y referencia un pago de ese mismo intento. `compra_servicio` conserva la secuencia y el importe por tramo, relacionado con el precio aceptado; `ticket` tiene QR opaco único y como máximo uno por servicio comprado. IDs persistentes usan `PG-`, `CO-`, `CS-` y `TI-`, con correlativos inicializados solamente por la migración.

El usuario aprobó una re-cotización autoritativa de la API antes de iniciar cada checkout: el pasajero debe aceptar cualquier cambio de precio. Se preserva la cotización inicial de `tramo_intento_compra`; cada precio aceptado se guarda aparte en `tramo_pago`, de modo que un rechazo, respuesta desconocida o reinicio no cambie el monto del pago ya intentado. Re-cotizar no reinicia el vencimiento original del hold de 15 minutos. El servicio de inicio de pago reserva el snapshot aceptado en una transacción corta antes de llamar al checkout externo, usa la clave persistida del pago y mantiene `Desconocido` ante resultados ambiguos; todavía no expone una ruta HTTP ni confirma compras o emite tickets. El repositorio bloquea el intento y revalida propiedad/pagos existentes al reservar, pero las pruebas fake no demuestran bloqueo ni enforcement de MySQL. Los checks de metadata tampoco demuestran aprobación de pago, atomicidad, al menos un tramo/ticket por compra ni disponibilidad por intervalo; faltan el endpoint HTTP, reconciliación/confirmación, emisión y recorridos runtime.

> **Superado:** las rutas HTTP de pago, la conciliación, la confirmación y la emisión de tickets están implementadas (`PagosController`, `ConciliacionesPagoController`, `ConfirmacionesCompraRepository`). Ver [datos](features/compra-y-pagos/data.md), [estados](features/compra-y-pagos/states.md) y [flujos](features/compra-y-pagos/flows.md). Para recorridos ejecutados, ver el [informe §7](../project-report.md#7-calidad-pruebas-y-gestión-de-configuración).

### Correos salientes (FIN-043)

`correo_saliente` (migración `CorreoSaliente`, script `scripts/database/20261223025042_CorreoSaliente.sql`) registra los correos simulados: PK `correo_saliente_id` autonumérica, `tipo` (`Compra` o `Devolucion`), `pago_id` (FK `pago`, `RESTRICT`), `destinatario`, `asunto`, `cuerpo`, `estado` (solo `Simulado`) y `creado_utc`. El índice único (`tipo`, `pago_id`) respalda «uno por tipo y compra/pago» (cada compra tiene un único pago). La fila se guarda en la transacción de confirmación de la compra o de la devolución. No guarda QR, tokens ni datos de la credencial de pago.

### Recuperación de contraseña (FIN-044)

La migración `RecuperacionContrasena` (script `scripts/database/20261223031851_RecuperacionContrasena.sql`) agrega `usuario.version_credencial` (`int`, `0` para las cuentas existentes) y la tabla `recuperacion_contrasena`: PK y FK `usuario_id` (`RESTRICT`, a lo sumo una por usuario), `token_hash` (SHA-256 en hexadecimal, único), `creado_utc`, `vence_utc` y `usado_utc`. No se guarda el token ni el enlace. Pedir y restablecer bloquean primero la fila de `usuario`; el restablecimiento cambia el hash de la contraseña, incrementa la versión y consume el token en una sola transacción.

### Agencias y vendedores (FIN-045-01)

La migración `VendedoresAgencias` ([script](../../scripts/database/20261226195641_VendedoresAgencias.sql) es aditiva: crea `agencia` (`agencia_id` GUID, `nombre` único sin distinguir mayúsculas ni tildes) y `vendedor_agencia` (`usuario_id` como clave primaria y `agencia_id`, ambas FK con `Restrict`), y admite `Vendedor` en `ck_rol_nombre`. La clave primaria garantiza una sola agencia por vendedor. En una base ya sembrada inserta además el rol `Vendedor` con el siguiente `RO-`; en una vacía lo crea la siembra. Las filas existentes no cambian.

El vínculo solo existe mientras la cuenta es vendedora: cambiar el rol lo borra en la misma transacción e incrementa `usuario.version_credencial`, que invalida los JWT anteriores. Desactivar la cuenta no lo borra, pero el mostrador comprueba `activo`.

### Venta de mostrador (FIN-045-02)

Una venta usa las mismas tablas que una compra web (`intento_compra`, `tramo_intento_compra`, `pago`, `tramo_pago`, `compra`, `compra_servicio`, `ticket`), así que ocupación, emisión y validación tienen una sola regla. No crea `hold_asiento` ni `correo_saliente`.

La migración `VentaMostrador` ([script](../../scripts/database/20261226214345_VentaMostrador.sql)):

- agrega `intento_compra.canal` (`Web` o `Mostrador`, `DEFAULT 'Web'`: las filas existentes y la versión anterior de la API durante el despliegue quedan como web) y vuelve `usuario_id` opcional;
- `ck_intento_compra_canal` exige usuario en `Web` y lo prohíbe en `Mostrador`: no hay cuentas ficticias ni el vendedor figura como comprador;
- crea `venta_mostrador`: PK y FK `compra_id`, `vendedor_id`, `agencia_id`, `medio_pago` (`Efectivo`), `clave_venta` y `huella` (idempotencia, única por vendedor), `nombre_pasajero` y `contacto_pasajero` opcionales.

El pago en efectivo es un `pago` `Aprobado`, con `importe_pagado` = `importe_esperado` y sin orden ni URL de Mercado Pago. Revertir la migración con ventas de mostrador falla en el primer paso, sin borrar nada.

Alternativas descartadas: tablas paralelas de venta y ticket (obligaban a duplicar ocupación y validación), una cuenta pasajera ficticia y atribuir la compra al vendedor (la mostraban en «Mis compras» de alguien).

### Lugares parados (FIN-048)

La migración `LugaresParados` ([script](../../scripts/database/20261227024506_LugaresParados.sql)) agrega, sin cambiar filas:

- `vehiculo.maximo_parados` (0 por defecto, `ck_vehiculo_maximo_parados` entre 0 y 50);
- `intento_compra.acepta_parados`, parte del contenido de la clave de creación;
- `tramo_intento_compra.parado` y `limite_reservado`. `ck_tramo_intento_lugar` reemplaza a `ck_tramo_intento_asiento`: las dos formas anteriores (sin asiento y sin salida, o con asiento, salida e intervalo) siguen igual y exigen `parado = 0`; la tercera es el lugar parado (salida e intervalo, sin número, con límite).

Un lugar parado o un cupo tomado es un tramo con un ticket emitido o con la reserva web vigente (`OcupacionAsientosCompra`). No hay tabla de retención aparte: el tramo ya guarda servicio, salida e intervalo, y vence con el intento. La carga de parados se calcula por segmento (`DisponibilidadAsientos.PicoParados`).

`limite_reservado` es el máximo (o la capacidad) vigente al reservar. La confirmación compara los tickets emitidos con el mayor límite bajo el que se vendió o reservó, así que bajar el máximo no invalida una reserva vigente. Las reservas anteriores a FIN-048 no lo tienen y se confirman como antes.

**Orden de bloqueos** de compra web, mostrador y confirmación: cuenta del vendedor o intento, `salida` por id, `servicio` sin asientos numerados por id y por último los contadores.

Alternativas descartadas: una tabla `hold_parado` (duplicaba los datos del tramo y había que mantenerlos juntos); tratar «sin asiento» como parado (confundía las filas guardadas y aflojaba la restricción); contar las ventas superpuestas en lugar del pico por segmento (rechazaba lugares libres).

### Identificadores de las entidades

**Formato acordado por el usuario:** los IDs propios son valores reales de tipo `string`, no códigos decorativos sobre otra PK. Se usan abreviaturas de dos letras seguidas de un guion y un correlativo, como `PA-1`. Las tres posiciones iniciales son el prefijo completo (`PA-`), por lo que `Substring(3)` extrae el sufijo (`1`). El corte MVP-004 mantiene este formato para `Salida` e incorpora el prefijo `IC-` aprobado para intentos; no generaliza la asignación al resto de las identidades candidatas.

**Abreviaturas aprobadas explícitamente por el usuario en el chat, incluida `US-` para Usuario:** esta tabla organiza el modelo existente; no aprueba por sí sola nuevas tablas, migraciones ni contratos. Los ejemplos con `1` ilustran el formato y coinciden con el inicio aprobado abajo; no definen el mecanismo de generación; el rango aprobado se detalla abajo.

| Entidad o tabla candidata con identidad propia | Prefijo aprobado | Ejemplo |
| --- | --- | --- |
| Salida operativa (MVP-004) | `SA-` | `SA-1` |
| Usuario | `US-` | `US-1` |
| Parada | `PA-` | `PA-1` |
| Tramo | `TR-` | `TR-1` |
| Servicio | `SE-` | `SE-1` |
| Tarifa | `TA-` | `TA-1` |
| IntentoCompra | `IC-` | `IC-1` |
| Compra | `CO-` | `CO-1` |
| Pago | `PG-` | `PG-1` |
| Ticket | `TI-` | `TI-1` |
| AsignacionAbonos | `AA-` | `AA-1` |
| Abono | `AB-` | `AB-1` |
| Validacion | `VA-` | `VA-1` |
| Dispositivo | `DI-` | `DI-1` |
| PosicionRecibida | `PR-` | `PR-1` |
| ConfiguracionUbicacion | `CU-` | `CU-1` |
| CambioAdministrativo | `CA-` | `CA-1` |
| `rol` | `RO-` | `RO-1` |
| `compra_servicio` | `CS-` | `CS-1` |
| `dispositivo_servicio` | `DS-` | `DS-1` |

**Corte preparado de MVP-004 (2026-11-16):** `salida` usa `salida_id` prefijado `SA-` y una fecha local de viaje (`date`); `asiento_salida` identifica cada plaza mediante la PK compuesta (`salida_id`, `numero_asiento`) y no representa ocupación ni disponibilidad. `servicio.salida_id` es opcional y conserva aparte `salida_catalogo_id`. La fuente incluye inventario de demostración 1..46 para `SA-1`; el 46 es cantidad de ese escenario, no máximo global de la entidad. Se generaron la migración EF `InventarioSalidaDemo` y `scripts/database/20261116181813_InventarioSalidaDemo.sql`; permanecen preparados, no aplicados a ninguna base de datos. La asignación de IDs operativa queda fuera de este corte.

**No se asigna un ID nuevo a cada concepto:** Itinerario no exige tabla propia; `usuario_rol` conserva la PK compuesta propuesta (`usuario_id`, `rol_id`), sin prefijo adicional; un índice único sobre `usuario_id` limita cada usuario a un único rol (FIN-018). Los prefijos técnicos anteriores solo aplicarían si se mantienen las identidades propias del ER candidato. `IntentoCompra` ya tiene representación física en el corte backend MVP-004; tablas de Pago y conceptos posteriores siguen pendientes. Usuario queda incluido en la regla con `US-` por confirmación explícita del usuario; esto no incorpora Identity/OpenIddict. La ampliación final no recibe identidades nuevas por esta tabla.

> **Superado (en parte):** `pago`, `compra`, `compra_servicio` y `ticket` ya existen. Los contadores implementados son `US-`, `RO-`, `SA-`, `IC-`, `PG-`, `CO-`, `CS-` y `TI-` (`ck_contador_prefijo`); paradas, tramos, servicios, tarifas, abonos y posiciones usan GUID en lugar de los prefijos de la tabla. Ver [contadores](features/cuentas-y-acceso/data.md#contadores) y [catálogo](features/catalogo/data.md#diccionario).

**Rol único y cuenta aparte (decisión de Diego, 2026-11-29, FIN-018):** cada cuenta tiene un solo rol. Un cobrador que quiera viajar como cliente usa otra cuenta de pasajero, con otro correo; con su cuenta de cobrador la API le rechaza la compra (`403`). Así la identidad de trabajo queda separada de la de cliente: un cobrador no valida un ticket comprado con su misma cuenta y la auditoría distingue quién vendió y quién validó. Hoy no hay registro ni alta administrativa de pasajeros, así que esa segunda cuenta solo existe si la crea el seed del reinicio local.

> **Superado:** existe el registro público de pasajeros (`POST /api/autenticacion/registro`); la regla de un solo rol se mantiene. Ver [cuentas y acceso](features/cuentas-y-acceso/README.md).

**Referencias y límites:** una FK hacia una identidad prefijada conservaría su valor `string` completo; no se reemplaza por el sufijo numérico. Los IDs no reemplazan QR opacos, credenciales de sesión ni referencias externas de pago y no conceden autorización. `Substring(3)` no valida el prefijo ni el número: antes de convertir el sufijo deben comprobarse formato y rango. La [referencia del ejemplo docente](../../.agents/skills/ctc-dda-blazor/references/prefixed-string-ids.md) explica la extracción y el máximo numérico, distintos del orden alfabético de strings.

**Política del correlativo aprobada explícitamente por el usuario en el chat; `IC-` se incorpora en el corte backend MVP-004:**

- Inicio en **1**, sin ceros de relleno: `PA-1`, `PA-9`, `PA-10`.
- Contador **independiente por entidad**: pueden coexistir `PA-1` y `US-1`.
- Los IDs **no se reutilizan tras borrados**; se aceptan huecos en la numeración.
- La **API asigna el ID**; el cliente no elige el identificador de un alta.
- Rango **de 1 a 50.000 inclusive por entidad**: por ejemplo, `PA-1` hasta `PA-50000`. Es un límite del proyecto, no del tipo numérico de C#.
- El límite corresponde a números asignados históricamente, no a la cantidad de registros existentes; borrar registros no libera sus números.
- Al agotarse el rango, la API debe **rechazar el alta con un error claro**, sin reiniciar en 1 ni guardar parcialmente. El texto y contrato concreto del error quedan para el diseño del alta.
- La validación exige el prefijo correspondiente y un sufijo entero entre 1 y 50.000 inclusive, sin ceros de relleno.

**Justificación de la no reutilización, aceptada explícitamente por el usuario en el chat:** un ID identifica un registro concreto, no un lugar libre. Si `PA-3` identificaba «Terminal», se borra y luego se asigna a «Plaza», una referencia antigua en un cliente, enlace o historial podría apuntar a otra parada. Es un escenario ilustrativo, no un incidente observado. Las claves foráneas ayudan a proteger las relaciones dentro de la base de datos, pero no todas las referencias externas. Conservar la identidad histórica evita esa ambigüedad; los huecos son válidos. No es una obligación técnica universal, sino una política elegida para este proyecto. Alcanzar el límite no autoriza reciclar números: una eventual ampliación del rango requeriría otra decisión.

**Mecanismo aprobado por el usuario:** contador durable por entidad, separado de los registros, con incremento transaccional y protección concurrente; formar el ID prefijado a partir del número asignado y conservar el contador tras borrados. El alta de intentos reutiliza `IContadoresRepository` dentro de la misma transacción; la migración es la única inicialización de `IC-`. `ReinicioLocal` no vuelve a insertar ese prefijo después de aplicar migraciones; el SQL aún no se aplicó. El ejemplo `Max + 1` sobre registros existentes por sí solo no garantiza estas propiedades.

**Pendiente de integración:** aplicar y probar en MySQL el incremento, locks, rollback, CHECK/FK e intervalo concurrente; la suite usa un transaction-contract fake, no una base real. El contador rechaza el agotamiento sobre 50.000 por su implementación compartida. La generación del SQL y la inspección del modelo no acreditan aplicación, enforcement, integración ni finalización del backlog.

> **Superado:** este pendiente es anterior a las suites contra MySQL real; ver su alcance y lo que falta repetir en el [informe §7](../project-report.md#7-calidad-pruebas-y-gestión-de-configuración) y [§8](../project-report.md#8-riesgos-y-pendientes).

### Diccionario y claves propuestas

| Tabla | Identidad y referencias propuestas | Integridad / nulabilidad propuesta |
| --- | --- | --- |
| `usuario`, `rol`, `usuario_rol` | PK `usuario_id`, `rol_id`; puente PK (`usuario_id`, `rol_id`), índice único sobre `usuario_id` y dos FK | Identidad académica única; un único rol por usuario; credencial segura fuera de este diseño; estado requerido. |
| `parada`, `tramo` | PK respectivas; tramo FK `origen_id`, `destino_id` | Ambos extremos NOT NULL y distintos; unicidad direccional del par por decidir con rutas. |
| `servicio` | PK `servicio_id`, FK `tramo_id` | Salida y llegada (`datetime(6)`, hora local de Uruguay, con `llegada > salida`), capacidad positiva y `requiere_asiento` NOT NULL. Sin cupos inferidos de la venta hasta definir política. |
| `tarifa` | PK `tarifa_id`, FK `tramo_id` **provisional** | Importe no negativo, vigencia; aplicabilidad a tramo o servicio y solapamiento de vigencias pendientes. |
| `compra` | PK `compra_id`, FK `pasajero_id` | Fecha e importe total congelado no negativo; existencia final solo tras aprobación verificada por API, disponibilidad confirmada y hold vigente. |
| `compra_servicio` | PK `compra_servicio_id`, FK `compra_id`, `servicio_id` | `orden` positivo, UNIQUE (`compra_id`, `orden`); `precio_aplicado` no negativo congela importe por tramo. Conexión, suma y secuencia se verifican en API. |
| Intento durable de compra | `intento_compra` (PK `intento_id`, FK `usuario_id`) y `tramo_intento_compra` (PK (`intento_id`, `orden`), FK de servicio, snapshot de cotización) preparados en MVP-004 | Conserva propietario, creación UTC, vencimiento original y los datos necesarios para reconstruir la respuesta existente. La cotización guardada no fija el precio final del pago. |
| Hold de asiento e intentos de pago | `hold_asiento` preparado con PK (`intento_id`, `orden`), referencias a selección, inventario y ocurrencias `ParadaSalida`; tablas de pago, compra y ticket ya están modeladas y migradas | El vencimiento deriva del intento, sin deadline duplicado. Se protegen solo asientos asignados y holds vigentes; los tramos sin asiento numerado se limitan por `servicio.capacidad` (FIN-048, [lugares parados](#lugares-parados-fin-048)). La política y la representación física de pagos están implementadas y se ejercitaron en el E2E del 2026-11-19; no se adopta la anterior FK opcional `pago.compra_id`. |
| `ticket` | PK `ticket_id`, FK `compra_servicio_id`, FK pasajero derivable de compra | UNIQUE `qr_opaco`, UNIQUE `compra_servicio_id` (un ticket por tramo comprado), asiento NULL solo si el servicio no lo requiere; vencimiento/estado y asiento coherentes en API. MVP-005 (migración `ConsumoTicket`, generada y sin aplicar a ninguna base): `usado_utc` NULL (sin usar) y `validado_por_usuario_id` NULL (FK `usuario`), con `ck_ticket_uso` (ambos nulos o ambos presentes); el consumo es un `UPDATE` condicional único. No hay tabla `validacion` implementada: los intentos rechazados no se registran. |
| `asignacion_abonos`, `abono` | PK respectivas; asignación FK `pasajero_id`; abono FK `asignacion_id`, `extremo_a_id`, `extremo_b_id` | Vigencia, estado, unidades iniciales y saldo; `0 <= saldo <= iniciales`, extremos distintos, UNIQUE QR. Exactamente dos por asignación de demo, iguales unidades iniciales y saldos independientes: transacción API, no CHECK entre filas. |
| `validacion` | PK `validacion_id`; FK `cobrador_id`, `servicio_id`; FK `ticket_id` y `abono_id` NULL | Fecha, resultado requeridos; ambos FK NULL solo para código desconocido, nunca ambos presentes; código presentado opaco registrado con política de privacidad por definir, saldo resultante NULL salvo consumo de abono. Intentos fallidos no consumen. |
| `dispositivo`, `dispositivo_servicio`, `posicion_recibida` | PK respectivas; puente FK `dispositivo_id`, `servicio_id`; posición FK `dispositivo_servicio_id` | Autorización/asociación vigente verificada en API; latitud/longitud completas y dentro de rango, `recibida_en` NOT NULL. Conservar posiciones aceptadas sin prometer analítica; última = recepción más reciente del servicio. |
| `configuracion_ubicacion` | PK `configuracion_id` | Periodicidad y umbral positivos, referencias académicas configurables; cálculo no persistido como precisión garantizada. |
| `cambio_administrativo` | PK `cambio_id`, FK `actor_id` | Acción, objeto afectado y fecha requeridos para operaciones delimitadas en RF-007; no duplicar estados de negocio. |

> **Superado (diccionario):** la auditoría es la tabla `auditoria_administrativa`; `validacion` no existe (la idempotencia usa `validacion_procesada`); `compra_servicio` guarda `importe`, no `precio_aplicado`; y un conjunto de abonos tiene un abono por tramo del itinerario (`FabricaAbonos`), no necesariamente dos. Ver [auditoría](features/cuentas-y-acceso/data.md), [abonos](features/abonos/data.md) y [compra](features/compra-y-pagos/data.md#compra_servicio).

**Alcance revisable de pagos:** la propuesta vigente usa la API de Mercado Pago con credenciales TEST y escenarios de prueba del proveedor, sin cobro real. El cliente de Checkout Pro Orders crea órdenes, consulta su estado y solicita una devolución completa; la API expone los endpoints de pago, persiste y reconcilia, y el cliente Web los consume. Esto se ejecutó de punta a punta con Checkout Pro TEST el 2026-11-19 ([PR #130](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/130)); el cliente Mobile tiene el código de compra pero no se ejecutó en ese E2E. La API deberá verificar el resultado del proveedor antes de emitir tickets, nunca confiar en el éxito indicado solo por el cliente. El adaptador valida referencia externa del pago local, importe y moneda, y solo considera aprobado `processed/accredited` con el importe completo; reembolsos parciales o totales no se consideran aprobaciones. El formato monetario de respuestas se interpreta estrictamente con cultura invariante. La solicitud de devolución no acredita su finalización; una consulta autoritativa posterior debe confirmarla. La lectura y validación de QR (MVP-005) y la producción permanecen pendientes; producción requiere otra decisión explícita.

> **Superado (QR):** la lectura y validación de QR están implementadas; ver [tickets y validación](features/tickets-y-validacion/README.md). El límite de pagos solo TEST sigue vigente.

### Acuerdo conceptual de compra, hold y reintentos

**Acuerdo conceptual incluido en la base evolutiva aprobada por Diego y Enzo, según lo informado por el usuario.** Un intento durable de compra agrupa intentos de pago conservados; es distinto del hold temporal y de una compra confirmada. El acuerdo conjunto previo definía cinco minutos; por decisión aprobada por Diego y Enzo (confirmación de Diego en la revisión cruzada del 2026-11-19), la duración vigente es **15 minutos configurables desde su creación en la API**. El corte backend preparado configura un valor positivo con default 15, fija el deadline al crear y no lo renueva al consultar. Los pagos, sus reintentos y la confirmación única por intento están implementados desde MVP-004; FIN-003 agrega la creación idempotente del intento mediante una clave de creación enviada por el cliente (decisión de Diego del 2026-12-04).

| Situación | Regla acordada |
| --- | --- |
| Rechazo definitivo con hold vigente | Permite otro pago dentro del mismo intento durable y del tiempo restante; conserva el anterior y el vencimiento original. |
| Pago pendiente o resultado desconocido, incluida falla de red | Bloquea otro pago hasta resolución autoritativa de la API, incluso después de vencer el hold; perder la respuesta no demuestra rechazo. |
| Aprobación verificada por la API, disponibilidad confirmada **y confirmación API antes del vencimiento original** | Puede confirmar una sola compra y sus tickets idempotentemente; solicitudes o notificaciones repetidas no deben duplicarlos. La igualdad con el vencimiento ya está expirada. |
| Vencimiento del hold | Libera el asiento para ese intervalo, pero no demuestra rechazo del pago ni resuelve por sí solo un resultado pendiente/desconocido; en cambio, al verificar después del vencimiento, una orden del proveedor todavía sin pagar (`created`) se cancela en Mercado Pago y el pago queda `Rechazado` (si la cancelación falla o la orden ya tiene un pago, el pago sigue como antes). Este cambio de comportamiento en pagos está implementado a la espera de que Enzo lo acuerde. |
| Aprobación después del vencimiento | No confirma compra ni emite tickets, aunque el asiento siga disponible. Registrar y seguir compensación/devolución hasta confirmación autoritativa; solicitarla no equivale a haber devuelto el pago. |

**Estado de los mecanismos:** pagos, seguimiento de devolución, checkout, verificación y mapeo del proveedor están implementados en código y se ejecutaron en el E2E del 2026-11-19. El esquema físico de intento y hold y el protocolo transaccional están preparados en fuente/migración: creación y revisión de disponibilidad ocurren en una transacción corta READ COMMITTED, que bloquea las salidas afectadas en orden ordinal estable y vuelve a leer los servicios tras el lock. Antes de asignar IC, el servicio confirma que cada `salida_id` asignado no cambió desde la lectura inicial y que `Servicio.Salida` (hora local de Uruguay) cae en la fecha de la fila `Salida` bloqueada; si el destino cambió aunque otra salida también esté bloqueada, o la fecha no coincide, falla cerrado sin intentar un lock tardío. Las pruebas fake no demuestran bloqueo o rollback en MySQL; el SQL está generado y no aplicado. El lock no se mantiene durante los quince minutos ni durante llamadas a proveedores. No hay cuota inferida para servicios sin asiento; la selección y la confirmación excluyen tanto holds vigentes como tickets confirmados con intervalos superpuestos de la misma salida (`OcupacionAsientosCompra`). La política aprobada compara la hora UTC de confirmación de la API —no una hora de aprobación del checkout— contra el vencimiento original; solo confirma estrictamente antes de esa fecha y con disponibilidad confirmada. Igualdad, demora posterior o falta de disponibilidad requieren seguimiento de devolución. La política `PoliticaConfirmacionCompra` valida offsets UTC y está integrada en la confirmación (`ConfirmacionesCompraRepository`). Una solicitud de devolución no demuestra que haya concluido: se confirma con una consulta autoritativa posterior. La integración con el proveedor TEST se ejecutó en el E2E del 2026-11-19 ([PR #130](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/130)), que observó una aprobación tardía con devolución; **no se autoriza un reemplazo simulado**. La aprobación sola no autoriza emisión sin disponibilidad y hold vigente.

**Cancelación por el pasajero (FIN-041):** el pasajero puede cancelar su intento en curso para no esperar el hold. No hay columna de estado nueva: cancelar vence el hold en ese momento (`hold_vence_utc` = ahora, bajo el lock de `intento_compra`). Si hay una orden de Mercado Pago `created` sin importe pagado, primero se cancela en el proveedor y el pago queda `Rechazado`; con compra, pago aprobado, devolución o importe pagado la cancelación se rechaza. Contrato: [API](../reference/api.md#intentos-de-compra-corte-http).

**Fuera del acuerdo:** transbordos todo-o-nada, límites por usuario, corte antes de salida, renovación y reintento después del vencimiento permanecen abiertos; no inferirlos de este hold.

### Escenarios esperados para revisión de Enzo

Checklist de diseño para implementación y revisiones futuras, **no pruebas ejecutadas**. La aprobación conceptual conjunta reportada por el usuario no acredita ejecución individual de estos escenarios; por eso permanecen sin marcar:

- [ ] Aprobación activa: API verifica aprobación, disponibilidad y hold vigente; una sola compra y sus tickets.
- [ ] Rechazo definitivo: reintenta durante el tiempo restante, conserva pagos y no reinicia el vencimiento.
- [ ] Pendiente/desconocido: también ante falla de red, bloquea otro pago hasta resolución autoritativa, aun vencido el hold.
- [ ] Hold vencido: libera el asiento/intervalo sin declarar rechazo ni resolver el pago.
- [ ] Aprobación posterior al vencimiento: no emite ni confirma aunque haya lugar; sigue devolución sin declararla completada hasta confirmación autoritativa.
- [ ] Notificación duplicada: no duplica compra, tickets ni efectos de compensación; distinguir notificación tardía de aprobación tardía sigue siendo cuestión de diseño.
- [ ] Holds superpuestos: no protegen simultáneamente el mismo asiento/salida en intervalos superpuestos; el mecanismo es el lock `FOR UPDATE` de la fila `salida` y su prueba concurrente en MySQL corresponde a FIN-003.

**Restricciones candidatas:** PK/FK y UNIQUE para QR, orden e identidad impiden referencias rotas y duplicados directos; CHECK de cantidades, importes y coordenadas restringe filas individuales. Para un solo uso se puede añadir indicador de consumo único en ticket y unicidad parcial mediante estrategia compatible con MySQL, pero el índice concreto queda para implementación. Tras verificar la aprobación con el proveedor, confirmar disponibilidad y comprobar hold vigente, la API debe crear compra y emisión completa de forma atómica e idempotente. También se propone transacción para asignación doble y validación con actualización condicional de estado o saldo y registro de intento; ante dos consumos simultáneos de ticket o última unidad solo uno confirma. FKs/CHECK por sí solos no verifican ruta conectada, pago aprobado, vigencia/autorización, asiento disponible por servicio ni igualdad entre dos filas. Las comprobaciones de asiento asignado automáticamente en Radial–Colonia son parte confirmada de la demo; los mecanismos de unicidad/capacidad y del hold acordado siguen sin definir.

> **Superado (mecanismos):** el hold y la ocupación se resuelven bajo lock de `salida`, y el consumo de tickets y abonos es atómico. Ver [compra y pagos](features/compra-y-pagos/states.md#intento-de-compra-y-hold) y [ADR 0009](adr/0009-qr-opaco-y-consumo-atomico.md).

## 3. Límites y trazabilidad

| Contrato | Cobertura del modelo | Fuente |
| --- | --- | --- |
| Identidad y configuración | Usuario/rol, paradas, tramos, servicio, tarifa, auditoría | RF-001/002/007; US-001/002/009; RN-12 |
| Itinerario y compra | Orden, precio congelado, pago aprobado/rechazado, ticket por servicio | RF-003/004; US-003/004; RN-01/02/05/06/07; CA-01/02/03 |
| Validación | QR opaco, intento desconocido o rechazado, ticket único, abono con saldo independiente | RF-005/006; US-005 a US-008; RN-03/04/08/09/10/11/13; CA-04 a CA-09; RNF-002/003 |
| Ubicación | Posiciones recibidas aceptadas y parámetros para última posición/estimación | RF-008/009; US-010 a US-012; RN-14/15; CA-11 a CA-14 |

> **Superado (DTO):** la API ya define sus DTO; ver la [API implementada](../reference/api.md).

El **dominio** expresa reglas y comportamiento; las tablas son una alternativa de almacenamiento y no contratos públicos. Los **DTO de API**, aún no definidos, deberán separar datos de compra, consulta y validación de las entidades persistidas: nunca exponer credenciales, precio mutable como precio pagado ni el estado completo dentro del QR. Para código inexistente, el DTO responde rechazo aunque `validacion` no tenga FK de recurso; una llamada sin autorización puede rechazarse antes de registrar un intento. Posiciones inválidas nunca reemplazan la última válida.

## 4. Decisiones abiertas para revisión humana

> **Superado (en parte):** el código ya resolvió la tarifa por tramo (1), la persistencia del intento y sus pagos (2), las rutas con orden propio (3), el abono en ambos sentidos (4) y el bloqueo de asientos (6). Sobre (5), no se guardan los intentos de validación salvo la respuesta por `idValidacion`; la retención sigue sin definir. Ver [catálogo](features/catalogo/data.md), [compra](features/compra-y-pagos/data.md) y [abonos](features/abonos/data.md). Esto describe la implementación, no registra una aprobación.

1. ¿Tarifa por tramo o por servicio y qué vigencia aplica al precio congelado? El FK de `tarifa` es provisional.
2. ¿Cómo se persiste el intento durable de compra que agrupa intentos de pago conservados y genera a lo sumo una compra confirmada? El vínculo conceptual y las reglas de reintento están acordados en §2; tablas, claves e índices siguen abiertos. También quedan por elegir producto de checkout, mapeo de estados externos y modo de verificar el resultado sin confiar en el cliente, además de persistencia/liberación del hold, comparación temporal autoritativa y ejecución/confirmación de devoluciones según la política acordada.
3. ¿Existe ruta persistida con orden propio o alcanza el tramo entre paradas y la secuencia de servicios? No equiparar ruta y tramo sin consigna.
4. ¿Cómo se vincula cada abono bidireccional con servicios y tramos inversos al validar? RN-13 autoriza ambos sentidos, no define la representación de rutas.
5. ¿Se conservan todos los intentos de validación, incluido QR desconocido, y con qué política de retención del código presentado? La referencia exclusiva a ticket/abono y las respuestas de API deben acordarse juntas.
6. ¿Qué garantiza la unicidad de asiento por servicio y qué ocurre ante concurrencia/cupo lleno? La asignación automática de la demo ya está decidida, no su algoritmo ni el mecanismo concurrente del hold por asiento/salida/intervalo acordado en §2.

**Puertas de dominio para implementación:** la aplicabilidad y vigencia de tarifas (1) y la correspondencia bidireccional abono–servicio (4) requieren decisiones futuras explícitas antes de implementar esas funciones; no son elecciones aprobadas por omisión ni por el FK provisional. La aprobación reportada acepta esta base conceptual evolutiva con esas puertas abiertas. Las restantes preguntas físicas y operativas también deben resolverse y revisarse en su ámbito antes de derivar migraciones o contratos definitivos; no se aprueba aquí el esquema físico.

## 5. Modelo conceptual complementario de la entrega final

> **Superado (estado de implementación):** rutas, calendario, salidas, vehículos, asientos, holds y confirmación de compra ya están implementados, aunque esta sección los describa como propuesta o pendientes. Ver [catálogo](features/catalogo/README.md) y [compra y pagos](features/compra-y-pagos/README.md). Las reglas conceptuales acordadas siguen vigentes.

**Propuesta complementaria, no esquema aprobado ni implementación.** Las mejoras del equipo se delimitan en [alcance final](../reference/final-scope.md); no son exigencias académicas explícitas. El UML/ER MVP incorpora el acuerdo conceptual de §2, sin resolver las preguntas físicas y operativas anteriores. Estos conceptos permiten discutir la ampliación sin decidir silenciosamente cómo migrar `tramo`, `servicio`, tarifas, pagos o abonos existentes.

| Concepto candidato | Relación e invariante de diseño |
| --- | --- |
| Ruta dirigida / variante | Secuencia de paradas con sentido explícito; variantes no comparten órdenes numéricos por inferencia. |
| Parada en ruta | Pertenencia y orden local; identificar la ocurrencia ordenada evita confundir visitas a una misma parada. |
| Calendario de operación | Días hábiles, fines de semana, feriados, vigencia y excepciones por bloque/variante; fuente acordada y transcripta en FIN-001. |
| Salida | Instancia fechada de una ruta dirigida, con secuencia y vehículo asignado; en FIN-001 genera `Servicio` MVP por par de paradas con hora publicada; FIN-002 agrega `salida.vehiculo_id` (nulo en filas previas); FIN-017 T4 agrega `salida.salida_catalogo_id` (nulo para `SA-1`, clave única con `fecha`) y el generador crea una salida por salida del catálogo y día con vehículo, paradas y asientos (ver [API](../reference/api.md#catálogo-de-horarios-fin-001)); migración `SalidasGeneradas` ([SQL](../../scripts/database/20261204164351_SalidasGeneradas.sql)). |
| Vehículo / configuración | Vehículo asignado determina plano académico 22/28/42/46; configuración contiene filas, posiciones y números únicos de asiento. Implementado en FIN-002: tabla `vehiculo` (`vehiculo_id` `VE-22`/`VE-28`/`VE-42`/`VE-46`, `nombre`, `cantidad_asientos` con CHECK 22/28/42/46) sembrada por la migración `VehiculosAsientos`; `ruta.vehiculo_id` y `salida.vehiculo_id` son FK opcionales con `RESTRICT`. El plano se calcula en código (`PlanosAsientos`), no se persiste. Plano 2+2 con pasillo central; numeración por fila de izquierda a derecha (ventanilla izquierda, pasillo izquierdo, pasillo derecho, ventanilla derecha: fila *f* = 4(*f*−1)+1…4*f*). Si la cantidad no es múltiplo de 4, la última fila tiene solo los dos asientos izquierdos (22, 42, 46); 28 son siete filas completas. **Supuesto del agente, no confirmado por Diego:** el orden de numeración dentro de la fila y que el último par esté a la izquierda numerado 4*k*+1 y 4*k*+2. Son configuraciones académicas, no planos oficiales de la flota. |
| Mapa ruta → vehículo (FIN-017 S4) | Aprobado por Diego: Nueva Palmira–Colonia y variantes por Polancos 46; Carmelo–Mercedes 42; Ombúes/Conchillas–Radial, Nueva Palmira–Carmelo y Nueva Palmira–Agraciada 28; la salida demo Radial→Colonia usa 46. Vive en código, en `VehiculosPorRuta` (`Data/Catalogo/HorariosPublicados.cs`, clave de ruta → asientos), no en la transcripción del horario publicado `horarios-invierno-2026.json`; la validación rechaza rutas inexistentes o configuraciones no soportadas y `tests/VehicleLayouts` falla si una ruta del catálogo queda sin vehículo. |
| Salidas compartidas (FIN-017 T11) | Decisión de Diego (L34: «Es el mismo ómnibus»; L36: «Es el mismo obmnibus q pasa y para en carmelo»): cada salida de «Nueva Palmira → Carmelo» con la misma hora y tipo de día que una de «Nueva Palmira → Colonia» es ese ómnibus (16 de las 18 salidas de «Nueva Palmira → Carmelo»; 05:20, 06:55, 09:40, 11:05, 12:30, 13:30, 16:25, 17:15, 18:00 y 19:20 según el tipo de día), y las tres salidas de 07:45 de «Nueva Palmira → Carmelo, por Polancos» lo son de «Nueva Palmira → Colonia, por Polancos». En el sentido inverso (L38: «Sí, es el ómnibus que viene de Colonia»), 17 de las 19 salidas de «Carmelo → Nueva Palmira» y las dos de 15:25 de «Carmelo → Nueva Palmira, por Polancos» (lunes a viernes y sábados) son el ómnibus de «Colonia → Nueva Palmira» (o «, por Polancos» de las 14:00) que pasa por Carmelo a esa hora **publicada** en el mismo tipo de día. Aquí la hora de la salida absorbida es la hora de la portadora en Carmelo, no la de su origen: la entrada de la lista indica la parada de la portadora (`OrdenParadaPortadora`, 3) y `Validar` comprueba que esa hora publicada coincide, que Carmelo es la primera parada absorbida y que las demás son una subsecuencia de las de la portadora; los pares Carmelo → … usan las horas publicadas de la portadora. Quedan propias «Carmelo → Nueva Palmira» 06:00 (lunes a viernes) y 06:55 (sábados), sin ómnibus de Colonia a esa hora en Carmelo; «Carmelo → Mercedes» no se toca. Las dos salidas de 21:10 de «Nueva Palmira → Carmelo» (lunes a viernes y sábados) no tienen salida de Colonia a esa hora y siguen siendo una `Salida` propia. El generador no crea una `Salida` para la salida absorbida: sus pares de paradas los genera la salida que la porta (una sola `Salida`, un solo inventario de 46 asientos, el vehículo de la ruta portadora), con las horas publicadas de esta. El horario publicado sigue mostrando las dos hojas sin cambios. La lista es explícita (`SalidasCompartidas`, `Data/Catalogo/HorariosPublicados.cs`) y `Validar` comprueba contra la transcripción que las paradas absorbidas son una subsecuencia de las de la portadora; no es una heurística. Si la salida portadora no opera ese día (baja o vigencia), la absorbida se genera por su cuenta. Otras salidas parecidas no se unifican sin confirmación. |
| Asiento de salida | Identidad de inventario = salida + asiento de su configuración; reutilizar vehículo no comparte inventario entre salidas. |
| Ocupación confirmada | Asiento de salida e intervalo de embarque/desembarque válido de esa misma ruta/salida; no permite superposiciones. |
| Selección / intento de compra | Selección de cliente no es ocupación confirmada. El intento durable agrupa pagos conservados y genera a lo sumo una compra confirmada según §2; duración vigente del hold: 15 minutos configurables según §2; representación física y mecanismos pendientes. La duración conjunta histórica de 5 minutos se registra allí como antecedente. |

Relaciones propuestas: una ruta dirigida contiene una secuencia de ocurrencias de parada y puede generar múltiples salidas según calendario; una salida usa un vehículo y su configuración, que define los asientos ofrecidos. Un asiento de salida admite múltiples ocupaciones solamente en intervalos no superpuestos. Un itinerario con transbordo refiere varias salidas y requiere selección/asignación independiente en cada una.

La regla formal `[a,b)` contra `[c,d)` y sus ejemplos se mantienen en [disponibilidad por intervalo](../reference/final-scope.md#4-disponibilidad-por-intervalo), junto con [estados de compra y discusiones históricas](../reference/final-scope.md#5-compra-y-estados-de-experiencia). El acuerdo actual de §2 rige la política de hold/reintentos/aprobación tardía reflejada allí; no sustituye sus requisitos ni los estados y criterios de finalización del [backlog vigente](../tasks.json). La confirmación atómica/idempotente del servidor es un acuerdo conceptual todavía sin implementación: PK/FK o un UNIQUE por asiento/salida no bastan para permitir reutilización y excluir superposición. Estrategia transaccional, representación física e índices requieren diseño y pruebas; no se proponen migraciones aquí.

**Relación ruta/salida con el MVP (decisión de Diego, FIN-001):** el catálogo es un conjunto de tablas aparte (`bloque_horario`, `ruta`, `parada_ruta`, `salida_catalogo`, `hora_salida`, `feriado`, `excepcion_calendario`) que **genera** `Servicio` fechados: uno por cada par de paradas con hora publicada en cada salida y día. Así la búsqueda, la administración, Mobile y la compra (MVP-004) siguen usando `Tramo` y `Servicio` sin cambios; `servicio.salida_catalogo_id` (opcional) registra el origen. Rediseñar la disponibilidad por intervalo sobre la salida completa queda para FIN-003. Detalle de contratos en la [API](../reference/api.md#catálogo-de-horarios-fin-001).

**Cambio de vehículo (FIN-002, política acordada por Diego el 2026-12-03):** el administrador puede cambiar el vehículo de una salida (`PUT /api/administracion/salidas/{salidaId}/vehiculo` y la tabla «Vehículos por salida» de Administración operativa). El cambio se acepta solo si cada asiento usado existe en el plano nuevo; si no, `409`. Cuentan como usados los asientos vendidos y los que tienen cualquier retención, también vencida, para no borrar historial. Si se acepta, se agregan o quitan filas de `asiento_salida` conservando los números y se actualiza la capacidad de los servicios con asignación de asiento. Toma el mismo bloqueo de la fila `salida` que la compra y la confirmación. `InventarioSalida.CrearAsientos` y `ReasignacionVehiculo` fallan sin plano inventado si falta el vehículo o la configuración es desconocida o incompatible.

### Horas y tarifas estimadas (FIN-017 T5)

**Decisión del equipo (Diego, 2026-11-23): «Estimar horas intermedias (marcadas)», «No los tengo todos, hace un estimativo, como base los que ya estan» y «Proporcional al tiempo de viaje».** Desvío deliberado del «no infieren» de FIN-001 (tarea hecha; su criterio no se edita): la transcripción JSON sigue fiel a la fuente y no contiene estimaciones; se calculan en código al sembrar el catálogo y se persisten marcadas (`hora_salida.estimada`, `tarifa.estimada`, `false` por defecto) para que los clientes las rotulen. Las horas publicadas nunca se reemplazan ni se marcan.

*Horas (`EstimadorHoras`, solo con datos publicados, determinista):* (1) referencia R(A→B) = mediana inferior de los minutos entre dos paradas consecutivas con hora en ambas, en esa dirección, sobre todas las salidas; (2) una parada sin hora entre dos horas publicadas (Polancos) reparte el tiempo publicado entre sus segmentos en proporción a R o, si falta R, en partes iguales (la mitad se redondea hacia arriba: 35 min → 18 + 17); (3) las paradas finales suman R(anterior→parada) a la hora anterior, con R recalculada incluyendo el paso 2. Una ruta que no se puede completar (sin R, tramo de 0 min o una hora que pasaría de medianoche) se informa y no recibe ninguna hora estimada. Resultado actual: se estiman Nueva Palmira–Carmelo (y sentido inverso, con variantes Polancos) y Polancos dentro de Palmira–Colonia. **Paso 0 (T6, decisión de Diego: «Usar el demo para Ombúes→Radial y que vos estimes el resto»):** las cuatro rutas sin ninguna referencia reciben una duración de referencia explícita de primera a última parada, declarada en `DuracionesReferencia` (no en el JSON) y marcada como estimada: Ombúes→Radial de Conchillas 30 min (igual que el servicio demo), Conchillas→Radial de Conchillas 10 min y Nueva Palmira↔Agraciada 30 min en ambos sentidos. Son aproximaciones del equipo de la distancia por ruta, no datos publicados; sus paradas intermedias (si las hubiera) se reparten con la regla 2. Con ellas `RutasSinReferencia` y `rutasSinHorasCompletas` quedan vacíos para el catálogo enviado y todas las rutas generan pares y tarifas estimadas (Ombúes→Radial usa la tarifa demo de 100, que no se estima; Conchillas→Radial 33 y Nueva Palmira↔Agraciada 100).

*Tarifas (`TarifasEstimadas`):* tasa = (100 + 250) UYU / (30 + 75) min = 10/3 UYU por minuto, derivada de las dos tarifas del escenario demo y sus duraciones programadas (cada una da la misma tasa por separado); importe = max(1, redondeo-mitad-hacia-arriba(minutos × tasa)) en pesos enteros (35 min → 117). Un `Tramo` es único para todas las rutas: si lo recorren en tiempos distintos se usa la mediana inferior de todos sus tiempos programados en el catálogo activo (no del rango generado). Vigencia: desde la fecha `desde` hasta el 31/12 del último año con calendario. Una tarifa no estimada que se superpone se conserva (no se agrega otra); una estimada ya existente no se duplica. Editar una tarifa estimada desde la administración la guarda como no estimada (L15, el administrador la confirmó; `TarifasService.ActualizarAsync`) y `TarifaDto` expone `estimada` solo de salida. Los clientes consultan las marcas así (T9): la búsqueda de itinerarios copia `Tarifa.Estimada` y la `HoraSalida.Estimada` de la salida del catálogo del servicio (`SalidaCatalogoId` + orden de embarque/desembarque) a `precioEstimado`, `salidaEstimada` y `llegadaEstimada` sin columnas nuevas; el intento guardado no las persiste y se derivan al reconstruirlo (`MarcasEstimacion`). La nota de la extensión 21/12–31/12 de Palmira–Colonia (`notaVigencia`) tampoco se persiste: se lee de la transcripción publicada mientras la vigencia guardada coincida con ella.

**Puertas pendientes:** mecanismos de hold/pago/devolución TEST. La política del hold y de aprobación posterior al vencimiento está acordada en §2; una entidad física de reserva temporal y sus estados no se dan por aprobados. No cambia la limitación TEST/sin producción ni se resuelven tarifa, checkout, implementación de reintentos, abonos o retención de validaciones. Las reglas conceptuales de §2 sí están acordadas; alcance y backlog remiten a este acuerdo sin cambiar sus requisitos, estados de tareas ni autoridad para acreditar finalización. La evidencia de horarios y sus límites está en [catálogo y fuente](../reference/final-scope.md#2-catálogo-y-evidencia-de-horarios); capacidades y planos no prueban asignaciones reales. La revisión cruzada debe preceder contratos definitivos.

## Claves foráneas e índices únicos (FIN-047)

MySQL no comprobaba una clave foránea cuando su columna encabezaba un índice único en el que otra columna era `NULL`. Regla: un índice único que empieza por una columna de clave foránea no tiene además otra columna anulable; en ese caso la clave foránea tiene su propio índice. `ux_salida_generada` y `ux_servicio_generado` empiezan por `salida_catalogo_id`, que es una clave foránea anulable y MySQL sí la comprueba. La migración `IndicesClavesForaneas` ([script](../../scripts/database/20261226232715_IndicesClavesForaneas.sql)) reordena `uq_intento_compra_usuario_clave` a (`clave_creacion`, `usuario_id`) y `uq_asignacion_abonos_vigente` a (`clave_itinerario`, `pasajero_id`, `vigente_desde`, `vigente`), y agrega `IX_asignacion_abonos_pasajero_id`. La unicidad no cambia y `usuario_id` nulo sigue válido para las ventas de mostrador. La migración no revisa las filas guardadas: no falla si hubiera referencias a usuarios inexistentes, y tampoco las corrige.
