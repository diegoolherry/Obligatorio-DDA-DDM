# Obligatorio Berruti — Informe académico del proyecto

**Última actualización:** 2026-12-14T09:55:00-03:00 (estado de `main` en `753f0c9`, tras los PR #238–#240).

> **Qué es este documento:** la fuente en Markdown del informe académico; la versión Word se genera a partir de él. El sistema es un proyecto académico con datos ficticios y credenciales de prueba. Hay una demostración publicada en Railway (§6); no es un producto comercial ni representa a la empresa que inspiró el caso.
>
> **Leyenda:** **Verificado** = respaldado por un PR o una prueba enlazados; **Decidido** = elección del equipo; **Planificado** = trabajo futuro; **Pendiente** = falta una decisión o una evidencia.
>
> **Autoridad:** el estado de cada tarea lo define [`tasks.json`](tasks.json); este informe lo resume y no lo reemplaza. Los PR se enlazan por número, sin copiar su evidencia. Cuando la revisión cruzada figura como «según informa Diego», no hay review registrada en GitHub.

## 1. Resumen y estado actual

**Obligatorio Berruti** es una plataforma de venta y validación de pasajes y abonos por tramo, inspirada en un operador real de transporte interdepartamental (Berrutti), sin afiliación ni aval. Tiene tres piezas:

- una **API** ASP.NET (`net10.0`) con Entity Framework Core y MySQL;
- una aplicación **Web** Blazor Web App con `InteractiveServer`, para pasajeros y administración;
- una aplicación **Mobile** Expo / React Native (TypeScript), para pasajeros y cobradores.

**Backlog al 2026-12-14**, contado desde [`tasks.json`](tasks.json): **81 registros = 50 originales + 31 hijos**. Los 50 originales y los 31 hijos están `done`. No hay tareas `pending` ni `blocked`. MVP-001 a MVP-010 están `done`.

| Tema | Estado | Evidencia |
| --- | --- | --- |
| Autenticación, roles y JWT (MVP-001, FIN-005, FIN-018, FIN-023) | **Verificado** (`done`) | [§5](#5-cortes-implementados) |
| Administración operativa, catálogo y vehículos (MVP-002, FIN-001, FIN-002, FIN-008, FIN-021, FIN-040) | **Verificado** (`done`) | [§5](#5-cortes-implementados) |
| Búsqueda, compra, pago TEST y tickets (MVP-003, MVP-004, FIN-003, FIN-004, FIN-017, FIN-041) | **Verificado** (`done`) | [#121](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/121)–[#131](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/131), [#150](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/150), [#206](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/206)–[#209](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/209) |
| QR y validación de tickets (MVP-005, FIN-013) | **Verificado** (`done`) | [#134](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/134)–[#136](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/136), [#183](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/183) |
| Abonos (MVP-006) | **Verificado** (`done`) | [#143](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/143)–[#146](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/146) |
| Panel administrativo y auditoría (MVP-007) y recorrido integrado (MVP-008) | **Verificado** (`done`); FIN-042 retira después tres consultas | [#158](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/158)–[#166](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/166), [#174](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/174), [#198](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/198)–[#203](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/203) |
| Ubicación y mapas (MVP-009, FIN-016, FIN-020, FIN-029) | **Verificado** (`done`) | [§5](#5-cortes-implementados) |
| Mobile: APK, tickets sin conexión y UX (FIN-009, FIN-014, FIN-015, FIN-025, FIN-026, FIN-030, FIN-033 a FIN-035) | **Verificado** (`done`) | [§5](#5-cortes-implementados) |
| Despliegue de API/MySQL y de Web en Railway (FIN-024, FIN-027) | **Verificado** (`done`), con los límites de la capa gratuita | [#176](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/176), [#177](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/177), [#217](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/217), [#223](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/223), [#224](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/224); [§6](#6-ambientes-factibilidad-y-recursos) |
| Retiro de tres consultas administrativas (FIN-042) | **Verificado** (`done`); PR #238–#240, MySQL en vivo pendiente | [§5](#fin-042--retiro-de-consultas-administrativas) |

**Lo que sigue abierto:** las pruebas `MySql*` contra MySQL real posteriores a FIN-042, la matriz final de trazabilidad, la factibilidad económica y legal, y la generación de la versión Word ([§8](#8-riesgos-y-pendientes)).

## 2. Contexto, problema y objetivos

- **Problema:** permitir a un pasajero buscar y comprar un itinerario de varios tramos, presentar un QR por tramo y consultar abonos; al cobrador, validar esos QR; y al administrador, preparar los datos de la demostración.
- **Objetivo demostrable:** el recorrido Ombúes → Radial de Conchillas → Colonia con dos tickets, validación de un solo uso y dos abonos con saldos independientes, más una consulta de ubicación. Criterios en [MVP §2](explanation/mvp.md#2-criterio-de-éxito-del-mvp).
- **Límites:** sin cobro real, sin datos financieros reales, sin integración con la empresa y sin validación de QR sin conexión ([MVP §13](explanation/mvp.md#13-fuera-del-mvp)). La entrega final suma catálogo y calendarios, planos académicos de vehículos y selección de asientos ([alcance final](reference/final-scope.md)); esas ampliaciones son elección del equipo, no requisitos explícitos de la consigna.

## 3. Requisitos y trazabilidad

| Entregable | Fuente vigente |
| --- | --- |
| Actores, flujos y reglas de negocio | [MVP](explanation/mvp.md) |
| Requisitos funcionales y no funcionales | [Requisitos](reference/requirements.md) |
| Historias y criterios de aceptación | [Historias de usuario](reference/user-stories.md) |
| Contratos de autenticación | [Contratos de autenticación](reference/auth-contracts.md) |
| API implementada | [Referencia de la API](reference/api.md) |
| Modelo de datos | [Modelo UML y ER](explanation/data-model.md), [entidades explicadas](explanation/entities-explained.md) |
| Estado, dependencias y responsables | [Backlog](tasks.json) |

Trazabilidad requisito → tarea, según la [tabla de requisitos](reference/requirements.md) y el estado del backlog:

| Requisito | Tarea | Estado de la tarea | PR principales |
| --- | --- | --- | --- |
| RF-001 acceso por rol | MVP-001, FIN-005, FIN-018, FIN-023 | `done` | [#37](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/37), [#86](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/86)–[#89](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/89), [#139](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/139), [#168](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/168) |
| RF-002 configuración operativa | MVP-002, FIN-001, FIN-002, FIN-008 | `done` | [#61](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/61)–[#68](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/68), [#75](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/75), [#147](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/147), [#82](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/82)–[#84](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/84) |
| RF-003 búsqueda de itinerario | MVP-003, FIN-017 | `done` | [#69](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/69)–[#71](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/71), [#152](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/152) |
| RF-004 pago TEST y tickets | MVP-004, FIN-003, FIN-004, FIN-041 | `done` | [#121](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/121)–[#131](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/131), [#150](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/150), [#206](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/206)–[#209](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/209), [#234](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/234) |
| RF-005 QR y validación de tickets | MVP-005, FIN-013 | `done` | [#134](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/134)–[#136](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/136), [#183](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/183) |
| RF-006 abonos | MVP-006 | `done` | [#143](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/143)–[#146](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/146) |
| RF-007 actor y fecha de operaciones administrativas | MVP-007 | `done`; FIN-042 retira solo las consultas de lectura | [#158](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/158)–[#166](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/166), [#196](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/196), [#198](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/198)–[#201](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/201), [#238](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/238)–[#240](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/240) |
| RF-008 y RF-009 ubicación y llegada aproximada | MVP-009, FIN-016, FIN-020, FIN-029 | `done` | [#72](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/72)–[#74](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/74), [#182](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/182), [#170](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/170), [#195](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/195) |

**Pendiente:** la matriz final requisito → historia → tarea → **prueba** (RNF-008) no está armada; esta tabla enlaza tareas y PR, no prueba por prueba. Los requisitos e historias se escribieron antes de FIN-042: sus menciones de consultas de pagos, validaciones y auditoría deben leerse junto con ese retiro (la obligación de registrar actor y fecha se mantiene).

## 4. Solución y decisiones tecnológicas

### Arquitectura

| Capa | Decisión |
| --- | --- |
| API | Controllers → Services → Repositories → `DbContext` de EF Core, cada Service y Repository detrás de su interfaz. DTOs propios, separados de las entidades. MySQL como motor; el esquema se define con migraciones de EF Core. |
| Web | Blazor Web App con `InteractiveServer`. Modelos y servicios propios, sin biblioteca compartida con la API. La URL de la API se configura por variable (`Api__BaseUrl`). |
| Mobile | Expo y React Native con TypeScript, Expo Router, vistas según el rol (pasajero y cobrador), NativeWind y el [sistema de diseño](explanation/ux-design.md). |
| Contratos | DTOs en la API y modelos propios en cada cliente, con JSON compatible; no hay referencia entre aplicaciones ([referencia](reference/auth-contracts.md)). |
| Integraciones | Mercado Pago (Orders API, solo TEST) para pagos; OpenRouter con un modelo gratuito para el asistente del pasajero (FIN-022). |

El modelo conceptual (ER y UML) fue aprobado como base evolutiva por Diego y Enzo y está en [data-model.md](explanation/data-model.md). Los identificadores son `string` con prefijo de dos letras y guion ([catálogo](explanation/data-model.md#identificadores-de-las-entidades)).

### Decisiones

| Decisión | Detalle | Origen |
| --- | --- | --- |
| **JWT sin estado** | HS256, vigencia de **7 días**, contraseñas guardadas como hash con `IPasswordHasher<Usuario>`; sin OpenIddict ni Identity. Riesgo aceptado: cerrar sesión no revoca el token ([detalle](reference/auth-contracts.md#decisiones-de-fin-005-jwt-y-hash-de-contraseñas)). | Diego, 2026-11-18 (FIN-005); [#86](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/86)–[#89](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/89), [#120](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/120). |
| **Rol único por usuario** | Cada usuario tiene un solo rol; un índice único lo impone en la base. | FIN-018, [#139](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/139). |
| **Hold de 15 minutos** | El asiento se reserva 15 minutos configurables desde la creación del hold, sin reinicio. Reemplaza los cinco minutos de la base conceptual previa. | Diego y Enzo, 2026-11-19. |
| **Baja lógica en el catálogo** | Bloques, rutas y salidas se dan de baja con `activo = 0`; feriados y excepciones se eliminan de verdad ([API](reference/api.md#administración-del-catálogo-fin-008)). | FIN-008. |
| **Mercado Pago Checkout Pro (Orders API) en TEST** | La API crea la orden, devuelve el link y verifica el resultado con el proveedor antes de confirmar la compra y emitir tickets. Solo credenciales de prueba. | MVP-004: [#123](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/123), [#124](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/124). |
| **QR opaco y consumo atómico** | El QR no lleva datos personales ni el estado del ticket; la validación consume el ticket o descuenta el abono de forma atómica y, en abonos, idempotente por `idValidacion`. | MVP-005 y MVP-006: [#135](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/135), [#144](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/144). |
| **Tickets de pagos devueltos** | Si el pago se devuelve, los tickets de esa compra se anulan. | Diego, 2026-11-19; FIN-013, [#183](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/183). |
| **Despliegue en Railway, capa gratuita** | API y MySQL administrada, y la Web como servicio aparte, con datos ficticios y pagos TEST; los clientes apuntan a la URL pública por configuración. En Production la API rechaza `root`; un pre-deploy migra y siembra sin borrar. | Diego, 2026-12-06 (FIN-024); [guía](how-to/deploy-railway.md). |
| **Siembra de 2027 acotada** | Solo enero a marzo de 2027 en Railway: el año completo (~160 MB) no entra en el volumen de 0,5 GB. El año completo se probó solo en local. | Diego, 2026-12-11 (FIN-028). |
| **Mapas** | Mapa público del inicio con OpenLayers.Blazor 2.6.0; ubicación del servicio y alta de paradas con LeafletForBlazor; Mobile con `react-native-maps`. Motivo del cambio en el inicio: LeafletForBlazor comparte el estado JS entre mapas y duplicaba marcadores. Descartadas por Diego: Leaflet directo con `IJSRuntime` y recarga completa. Sin clave de Google Maps, el APK oculta el mapa. | FIN-029 ([#195](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/195)), FIN-016, FIN-020, FIN-025. |
| **Retiro de consultas administrativas** | Se quitan las pantallas y endpoints de lectura de pagos TEST, validaciones registradas e historial de auditoría. Se conservan las escrituras de auditoría (con actor y fecha), la entidad, el esquema, las migraciones y las validaciones del cobrador. | FIN-042; [#238](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/238)–[#240](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/240). |

## 5. Cortes implementados

Cada tarea se trabajó en una rama propia y se entregó en uno o más PR con revisión cruzada entre Diego y Enzo. El detalle de pruebas de cada una está en su `evidence` de [`tasks.json`](tasks.json).

| Tarea | Qué entrega | PR |
| --- | --- | --- |
| **MVP-001** — autenticación y roles | Cuentas, ingreso y autorización por rol en la API; ingreso en Web y Mobile; migraciones y reinicio local. | [#37](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/37), [#52](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/52), [#55](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/55), [#56](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/56), [#59](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/59), [#60](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/60) |
| **MVP-002** — administración operativa | Esquema operativo, administración en API y Blazor, demo idempotente, diagnóstico local. | [#61](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/61)–[#68](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/68) |
| **MVP-003** — búsqueda | Endpoint público y pantallas Web y Mobile. | [#69](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/69)–[#71](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/71) |
| **MVP-004** — compra, pago TEST y tickets | Base de compra, holds, checkout Mercado Pago TEST, confirmación y tickets con QR opaco; compra en Web y Mobile; correcciones del recorrido E2E. | [#121](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/121)–[#131](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/131) ([guía de conceptos](explanation/mvp-004-defensa-conceptos.md)) |
| **MVP-005** — QR y validación | Mockups, API de tickets con validación atómica y Mobile (tickets del pasajero y validación del cobrador con cámara). El escaneo con dos celulares quedó registrado en #141. | [#134](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/134)–[#136](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/136), [#141](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/141), [#142](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/142) |
| **MVP-006** — abonos | Mockups, API (dos abonos con saldos independientes, validación atómica e idempotente), Web (administración y «Mis abonos») y Mobile. | [#143](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/143)–[#146](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/146), [#157](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/157) |
| **MVP-007** — panel administrativo y auditoría | Usuarios de demostración, asignación de roles y auditoría de abonos, paradas, tramos, servicios, tarifas y catálogo. Sus consultas de pagos, validaciones y auditoría se retiran después en FIN-042. | [#158](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/158)–[#166](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/166), [#196](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/196), [#198](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/198)–[#202](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/202) |
| **MVP-008** — integración y demostración | Aviso de demostración académica en Web y Mobile; E2E Web local del 2026-12-11. Los estados de Mobile constan por reporte de Diego. | [#174](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/174), [#203](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/203) |
| **MVP-009** — ubicación de demostración | API de publicación y consulta; el cobrador publica y el pasajero consulta en Mobile y Web. | [#72](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/72)–[#74](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/74) |
| **FIN-001, FIN-008** — catálogo y su administración | Horarios de invierno 2026 en la API y página de horarios; ABM de bloques, rutas y salidas con baja lógica. | [#75](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/75), [#76](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/76), [#82](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/82)–[#84](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/84) |
| **FIN-002, FIN-003, FIN-004** — vehículos, disponibilidad y asientos | Planos académicos de vehículos, disponibilidad por intervalo, elección de asiento y clave de creación idempotente, suite MySQL de carreras; selección web de asientos y E2E en navegador. | [#147](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/147)–[#151](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/151), [#206](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/206)–[#211](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/211) |
| **FIN-005, FIN-018, FIN-023** — seguridad de cuentas | JWT sin estado y hash de contraseñas; rol único; alta de cuenta de pasajero en API, Web y Mobile. | [#86](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/86)–[#89](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/89), [#120](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/120), [#139](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/139), [#168](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/168), [#172](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/172) |
| **FIN-006, FIN-009** — offline-first en Mobile | Análisis ([documento](explanation/offline-first-mobile.md)); tickets y QR disponibles sin conexión y aviso de conectividad. La compra, el pago y la validación siguen en línea. | [#77](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/77), [#178](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/178), [#179](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/179) |
| **FIN-010, FIN-011** — diseño y accesibilidad | Sistema de diseño, NativeWind y diseño Web; accesibilidad de la validación y textos. | [#78](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/78)–[#81](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/81) |
| **FIN-012** — filas bloqueadas | La API responde de forma acotada (409) cuando MySQL retiene filas. | [#85](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/85) |
| **FIN-013** — pago devuelto | Se anulan los tickets de una compra devuelta; suite MySQL. | [#183](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/183), [#193](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/193) |
| **FIN-014 a FIN-016, FIN-026, FIN-030, FIN-033 a FIN-035** — Mobile | Expo Router, pestañas por rol, mapa de ubicación, detalle del servicio en pantalla aparte, selección de asiento por tramo, calendario nativo, Validar con lista → detalle y aviso «Sin conexión» compacto. | [#133](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/133), [#137](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/137), [#182](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/182), [#188](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/188), [#191](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/191), [#219](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/219)–[#222](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/222) |
| **FIN-017** — venta de todo el catálogo | Venta de todos los tramos del catálogo, ubicación paginada, etiquetas «estimado» y una salida por ómnibus en horarios compartidos. | [#152](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/152)–[#154](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/154), [#167](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/167) |
| **FIN-019, FIN-020, FIN-021, FIN-029, FIN-040** — Web | «Mis compras» con QR, mapa de ubicación, alta de paradas con mapa, mapa público del inicio, eliminar parada. | [#155](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/155), [#156](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/156), [#170](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/170), [#175](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/175), [#195](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/195), [#236](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/236) |
| **FIN-022** — asistente de IA | API y panel Web del asistente con compra precargada, sobre un modelo gratuito de OpenRouter. | [#184](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/184), [#185](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/185) |
| **FIN-024, FIN-027** — despliegue | API y MySQL en Railway; después la Web. Ver [§6](#6-ambientes-factibilidad-y-recursos). | [#176](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/176), [#177](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/177), [#217](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/217), [#223](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/223), [#224](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/224) |
| **FIN-025** — APK Android | APK instalable con EAS Build (perfil `preview`) contra Railway ([guía](how-to/mobile-apk-eas.md)). | [#187](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/187) |
| **FIN-028, FIN-031, FIN-036 a FIN-039, FIN-041** — datos y correcciones | Datos de 2027 (enero a marzo en Railway); diagnóstico de «Ombúes» (era la decodificación de `curl.exe`, no la base); no ofrecer salidas que ya partieron; llegada de salidas compartidas; título del checkout; vencimiento del hold en hora de Uruguay; cancelar un intento de compra en curso. | [#205](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/205), [#210](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/210), [#215](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/215), [#227](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/227)–[#230](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/230), [#232](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/232), [#233](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/233)–[#235](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/235) |

### FIN-042 — retiro de consultas administrativas

**Estado: `done` (2026-12-14).** Los tres PR están fusionados en `main` (`753f0c9`): [#238](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/238) (pagos TEST), [#239](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/239) (validaciones registradas) y [#240](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/240) (historial de auditoría). Retiran las páginas, endpoints, clientes, DTO, servicios, repositorios y pruebas exclusivos de esas consultas, y conservan la compra y el pago, la validación del cobrador, las escrituras de auditoría y el esquema.

| Punto | Estado |
| --- | --- |
| Fusión de #238–#240 | **Verificado** (PR fusionados el 2026-12-14). |
| Verificación sobre el `main` resultante (compilación, suites, MySQL, recorridos de compra, Mobile y administración) | **Verificado** sobre `main` aislado (`753f0c9`): API y Web compilan con 0 advertencias y 0 errores; los 32 proyectos de prueba terminan con exit 0 (los de MySQL, en modo plan o unitario). Recorrido Mobile realizado por Diego. **Pendiente:** las pruebas `MySql*` contra MySQL real, por falta de credenciales de prueba en el equipo de verificación. |
| Hallazgo `R3-001` de la revisión nativa de #239 | **Descartado por inspección:** el diff de #239 en la API solo borra la consulta de lectura de validaciones y su registro en DI; el camino de validación del cobrador no cambia. No hay prueba MySQL en vivo que lo respalde. |
| Revisión cruzada de Diego y paso a `done` | **Verificado** (2026-12-14, [`tasks.json`](tasks.json)). |

## 6. Ambientes, factibilidad y recursos

| Apartado | Estado |
| --- | --- |
| Desarrollo | Todo corre en local: API y Web con el SDK de .NET (`net10.0`), Mobile con Node y Expo ([versiones](../src/Mobile/package.json)). Base MySQL local descartable, con migraciones y datos de demostración reproducibles ([reinicio](how-to/local-database-reset.md)). Arranque en el [tutorial](tutorials/first-local-run.md). |
| API y MySQL en Railway (FIN-024) | **Verificado** según el backlog y la [guía](how-to/deploy-railway.md): desplegado desde `main` con HTTPS, catálogo 200, ingreso inválido 401 y compra TEST en Web con QR. Plan gratuito (decisión de Diego): los servicios se duermen y el primer pedido tarda; que el crédito mensual alcance sigue **pendiente** de comprobar. |
| Web en Railway (FIN-027) | **Verificado** según el backlog: despliegue desde `main` con `Api__BaseUrl` por variable; ingreso, checkout TEST, Ubicación y reconexión SignalR comprobados. Pago y QR del recorrido desplegado: según reporte de Diego. |
| Datos desplegados | Ficticios. Servicios de 2026 y de enero a marzo de 2027, tras un respaldo (FIN-028). Abril a diciembre de 2027 **no** están sembrados. No se consumió un abono con vigencia 2027: solo sería posible desde enero de 2027 (decisión de Diego). |
| Mobile (FIN-025) | APK Android de prueba con EAS Build (#187), probado por Enzo en un dispositivo físico contra Railway, según reporte de Diego. Sin clave de Google Maps el mapa se oculta (desvío aceptado del AC4). iOS y tiendas, fuera de alcance. |
| Secretos | `Jwt__Key`, credenciales TEST de Mercado Pago, cadena de conexión y `OpenRouter__ApiKey` viven como variables de la plataforma o en un archivo local privado; no se versionan. |
| Pagos | Cuentas y credenciales TEST de Mercado Pago ([pruebas de compra](how-to/purchase-test-checks.md)); sin cobros reales. |
| Factibilidad económica y legal | **Pendiente** de documentar: licencias, privacidad de cuentas y ubicación, uso de marca. |

## 7. Calidad, pruebas y gestión de configuración

### Pruebas automatizadas

Las suites están en [`tests/`](../tests) (44 carpetas versionadas) y son proyectos de consola que se ejecutan con `dotnet run --project` o `node --test`. Protegen los invariantes de autorización, pagos, QR, abonos y concurrencia. Los resultados por tarea están en la `evidence` de [`tasks.json`](tasks.json) y en su PR; este informe no los repite.

| Grupo | Suites (ejemplos) | Qué protege |
| --- | --- | --- |
| Autenticación y sesiones | `AuthenticationContracts`, `AuthenticationSessions`, `AdministrativeRoles` | Ingreso, JWT, rol único, rechazos por rol. |
| Compra y pagos | `PaymentContracts`, `PurchaseHolds`, `PurchaseHoldSchema`, `PassengerPurchases` | Estados del pago, holds, cancelación, aislamiento entre pasajeros. |
| Tickets y abonos | `TicketValidation`, `AbonoAssignment`, `AbonoValidation` | Validación única, saldos independientes, sin saldo negativo, idempotencia. |
| Catálogo y vehículos | `RouteCatalog`, `VehicleLayouts`, `OperationalAdministration` | Calendarios, planos y administración. |
| Ubicación y asistente | `Geolocation`, `PassengerAssistant` | Publicación solo del cobrador asignado; asistente. |
| Web | `WebAuthentication`, `WebPurchase`, `WebAbonos`, `WebMisCompras`, `WebMap`, `WebAssistant`, `WebVehicles` | Servicios y guardas de la Web. |
| Mobile | `Mobile*` (autenticación, compra, tickets, validación, abonos, ubicación, conectividad, navegación) | Servicios y pantallas de Mobile. |
| MySQL real | `MySqlPurchase`, `MySqlTicketValidation`, `MySqlAbonos`, `MySqlVehicles`, `MySqlPersistence`, `MySqlAdministration` | Concurrencia y persistencia contra MySQL; requieren una base local. |
| Arranque y diagnóstico | `ApiLocalEnv`, `DemoAdministratorPreparation`, `LocalMigrationDiagnostics` | Scripts de arranque, demostración y diagnóstico local. |

Las suites sin red usan dobles para el transporte y el proveedor de pagos y **no** prueban llamadas reales ni concurrencia real; eso lo cubren las suites MySQL y los recorridos manuales.

### Recorridos manuales (resumen)

| Recorrido | Evidencia |
| --- | --- |
| Compra con Mercado Pago TEST, aprobación tardía y devolución | [#130](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/130), [#211](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/211) (FIN-004, E2E en navegador). |
| Escaneo de QR con dos celulares | [#141](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/141) (MVP-005). |
| Abonos con dos celulares y E2E Web+API | MVP-006 (`evidence` en el backlog). |
| E2E Web del panel administrativo y de la demostración (2026-12-11) | MVP-007 y MVP-008 (`evidence` en el backlog). Los estados de Mobile de MVP-008 se verificaron por reporte de Diego, no se observaron en esa corrida. |
| Compra, tickets y espera en el APK contra Railway | FIN-025, según Enzo vía Diego. |
| Correcciones desde producción (2026-12-13) | FIN-036 a FIN-038. |

### Gestión de configuración

- Una rama por tarea del backlog y un PR por rama; la revisión cruzada se hace sobre ese PR.
- Los scripts SQL de cada migración se generan con `dotnet ef migrations script` y se versionan en `scripts/database/`; no se editan a mano.
- La integración continua del repositorio ([docs-validation](../.github/workflows/docs-validation.yml)) valida documentación; las suites se ejecutan localmente y su resultado se registra en el PR y en el backlog.
- Las claves viven fuera del repositorio ([guía](how-to/local-database-reset.md)).

## 8. Riesgos y pendientes

### Riesgos

| Riesgo | Estado |
| --- | --- |
| **JWT sin revocación.** Un token robado o un cambio de rol siguen surtiendo efecto hasta los 7 días. | Riesgo aceptado por Diego; reducir la vigencia o revocar exige otra decisión. |
| **Hora que define el vencimiento del hold.** La API compara la hora en que verifica el pago, no la de aprobación; quien paga a tiempo pero vuelve tarde recibe una devolución. | Registrado en [#130](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/130); **sin decisión posterior en este informe**. Un E2E de FIN-004 cubre la aprobación tardía con devolución pendiente. |
| **Pruebas MySQL en vivo después de FIN-042.** No se repitieron contra MySQL real ([§5](#fin-042--retiro-de-consultas-administrativas)). | **Pendiente.** |
| **Capa gratuita de Railway.** Servicios que se duermen, volumen de 0,5 GB y crédito mensual no confirmado como suficiente. | Aceptado para la demo; datos 2027 acotados a enero–marzo. |
| **Mobile.** Mapa oculto en el APK sin clave de Google Maps; sin iOS ni tiendas. | Desvío aceptado (FIN-025). |
| **Revisiones sin registro en GitHub.** Varias revisiones cruzadas constan «según informa Diego». | La trazabilidad queda en `tasks.json`, sin inventar reviews. |
| **Avisos de `npm audit` en dependencias de Mobile.** | Sin remediar; la auditoría registrada es histórica y no se repitió. |
| **Pagos TEST ≠ producción.** | No se verificó nada contra cobros reales ni se autoriza hacerlo. |

### Pendientes

| Tarea | Qué falta |
| --- | --- |
| **FIN-042** | Repetir `MySqlPurchase`, `MySqlTicketValidation` y las demás pruebas `MySql*` con MySQL real. |
| Trazabilidad | Matriz final requisito → historia → tarea → prueba (RNF-008). |
| Alternativas descartadas | Documentar con su justificación solo las que tengan respaldo humano. |
| Factibilidad | Económica y legal, ver [§6](#6-ambientes-factibilidad-y-recursos). |
| Entrega | Generar la versión Word a partir de este informe. |

No hay fecha final confirmada en este informe.

## 9. Cronograma y proceso del equipo

### Cronograma (según fechas de fusión de los PR y de cierre en el backlog)

| Período | Hito |
| --- | --- |
| Octubre de 2026 | Modelado conceptual y fundación de API, Web y Mobile (MVP-001, MVP-010). |
| 2026-11-09 a 2026-11-20 | Autenticación, administración operativa, búsqueda, ubicación, catálogo, diseño y compra con pago TEST (MVP-001 a MVP-004, MVP-009, FIN-001, FIN-008 a FIN-012). |
| 2026-11-25 a 2026-11-29 | QR y validación; navegación Mobile; rol único (MVP-005, FIN-014, FIN-015, FIN-018). |
| 2026-12-03 a 2026-12-09 | Abonos, vehículos y disponibilidad, venta del catálogo, despliegue en Railway, APK, asistente y panel administrativo (MVP-006, MVP-007, FIN-002, FIN-003, FIN-017, FIN-022 a FIN-025). |
| 2026-12-11 a 2026-12-14 | Cierre de MVP-007 y MVP-008, selección de asientos, despliegue Web, mejoras Mobile y correcciones de producción; retiro de consultas administrativas (FIN-042). |

### Proceso

- **Equipo:** Diego y Enzo. Cada tarea tiene responsable y revisor; Diego revisa las tareas de Enzo y viceversa.
- **Backlog:** [`tasks.json`](tasks.json) es la única fuente de estados. Las tareas grandes se descomponen en hijos con `parentId`; el padre se cierra solo cuando todos sus hijos y sus criterios originales están cumplidos. Una tarea `done` no se reabre.
- **Flujo:** una rama por tarea, un PR por rama, revisión cruzada sobre el PR y pruebas automáticas obligatorias para autorización, pagos, QR, abonos y concurrencia. El resto se verifica con un recorrido manual descrito en el PR.
- **Convenciones de código:** las [skills del proyecto](../.agents/skills/ctc-project-conventions/SKILL.md) fijan las reglas de Blazor, C# y React Native del curso.
- **Este informe:** se actualiza una vez por semana, con enlaces a los PR y sin copiar evidencia. La versión Word se genera después.
