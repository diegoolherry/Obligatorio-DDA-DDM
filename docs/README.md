---
title: Mapa de la documentación
owner: TBD
sources:
  - AGENTS.md
verified: 6422ca7
status: current
---

# Documentación de Obligatorio Berruti

Proyecto académico de pasajes y abonos por tramo, con datos ficticios y pagos de prueba; no es un sistema oficial. Este mapa enlaza todo `docs/`, agrupado por propósito.

El [backlog](tasks.json) y el [informe académico](project-report.md) son las fuentes autoritativas de estados, decisiones y evidencia; acá no se copian. Para ejecutarlo en tu máquina, seguí el [primer arranque local](tutorials/first-local-run.md).

## Recorridos según quién lee

| Lector | Orden sugerido |
| --- | --- |
| Persona nueva en el código | [Primer arranque](tutorials/first-local-run.md) → [Contexto](explanation/architecture/c4-context.md) → [Contenedores](explanation/architecture/c4-containers.md) → [Glosario](reference/glossary.md) → la [funcionalidad](#funcionalidades) a tocar |
| Revisión o defensa | [MVP](explanation/mvp.md) → [Requisitos](reference/requirements.md) → [ADR](#decisiones-adr) → [Clasificación de datos](explanation/security/data-classification.md) → [Informe](project-report.md) |
| Operación | [Despliegue](explanation/architecture/deployment.md) → [Railway](how-to/deploy-railway.md) → [Configuración](reference/configuration.md) → [Errores](reference/errors.md) → [Problemas conocidos](how-to/troubleshooting.md) |

## Autoridad del proyecto

- [Backlog](tasks.json): estados, responsables, dependencias y criterios de aceptación.
- [Informe académico](project-report.md): decisiones, evidencia y pendientes.

## Tutoriales

- [Primer arranque local](tutorials/first-local-run.md): iniciar API, Web y Mobile.

## Guías prácticas

- [Comprobar la sesión de la API](how-to/api-session-checks.md): autenticación JWT de la API local.
- [Direcciones cliente/API](how-to/client-api-configuration.md): elegir a qué API apunta cada cliente.
- [Desplegar en Railway](how-to/deploy-railway.md): API, MySQL y Web.
- [Demostración 2027](how-to/fin-028-demo-2027.md): sembrar servicios de 2027.
- [Bases MySQL locales](how-to/local-auth-database.md): preparar las bases para revisión.
- [Recrear la base local](how-to/local-database-reset.md): migrar o reiniciar.
- [Vender en el mostrador](how-to/vender-en-el-mostrador.md): vender, imprimir y reimprimir en la agencia.
- [APK con EAS](how-to/mobile-apk-eas.md): publicar Mobile como APK de prueba.
- [Ingreso Mobile](how-to/mobile-passenger-login.md): pasajero y cobrador.
- [Persistencia MySQL](how-to/mysql-persistence-checks.md): comprobar cuentas y contadores.
- [Verificar la compra](how-to/purchase-test-checks.md): Mercado Pago TEST.
- [Problemas conocidos](how-to/troubleshooting.md): arranque local.
- [Ingreso Web](how-to/web-passenger-login.md): ingreso de demostración.

## Referencia

- [Glosario](reference/glossary.md): términos del dominio.
- [API implementada](reference/api.md): contratos HTTP y límites.
- [OpenAPI](reference/openapi.json): contrato generado; no se edita a mano.
- [Contratos de autenticación](reference/auth-contracts.md): ingreso, JWT y hash.
- [Roles y permisos](reference/roles-permissions.md): quién puede llamar cada ruta.
- [Errores](reference/errors.md): rechazos de la API.
- [Configuración](reference/configuration.md): claves de API, Web y Mobile.
- [Requisitos](reference/requirements.md): requisitos del MVP.
- [Historias de usuario](reference/user-stories.md): historias y criterios.
- [Alcance final](reference/final-scope.md): ampliaciones de la entrega final.

## Explicaciones

### Producto y dominio

- [MVP](explanation/mvp.md): alcance, flujos y reglas de negocio.
- [Modelo de datos](explanation/data-model.md): modelo conceptual; marca las partes superadas.
- [Entidades explicadas](explanation/entities-explained.md): para qué sirve cada concepto.
- [Diseño UX](explanation/ux-design.md): guía visual y de experiencia.
- [Offline-first en Mobile](explanation/offline-first-mobile.md): análisis del material del curso.
- [Defensa de MVP-004](explanation/mvp-004-defensa-conceptos.md): conceptos que van más allá de la clase.

### Arquitectura

- [Contexto (C4 nivel 1)](explanation/architecture/c4-context.md): actores y sistemas externos.
- [Contenedores (C4 nivel 2)](explanation/architecture/c4-containers.md): unidades desplegables.
- [Despliegue](explanation/architecture/deployment.md): ambientes y flujo de publicación.

### Funcionalidades

| Funcionalidad | Qué cubre | Documentos |
| --- | --- | --- |
| [Cuentas y acceso](explanation/features/cuentas-y-acceso/README.md) | Registro, ingreso, roles y auditoría | [Datos](explanation/features/cuentas-y-acceso/data.md) · [Flujos](explanation/features/cuentas-y-acceso/flows.md) |
| [Catálogo](explanation/features/catalogo/README.md) | Horarios, oferta, tarifas y vehículos | [Datos](explanation/features/catalogo/data.md) · [Estados](explanation/features/catalogo/states.md) · [Flujos](explanation/features/catalogo/flows.md) |
| [Compra y pagos](explanation/features/compra-y-pagos/README.md) | Búsqueda, hold, pago y confirmación | [Datos](explanation/features/compra-y-pagos/data.md) · [Estados](explanation/features/compra-y-pagos/states.md) · [Flujos](explanation/features/compra-y-pagos/flows.md) |
| [Tickets y validación](explanation/features/tickets-y-validacion/README.md) | QR de tickets y validación del cobrador | [Datos](explanation/features/tickets-y-validacion/data.md) · [Estados](explanation/features/tickets-y-validacion/states.md) · [Flujos](explanation/features/tickets-y-validacion/flows.md) |
| [Abonos](explanation/features/abonos/README.md) | Asignación, saldo y consumo | [Datos](explanation/features/abonos/data.md) · [Estados](explanation/features/abonos/states.md) · [Flujos](explanation/features/abonos/flows.md) |
| [Ubicación](explanation/features/ubicacion/README.md) | Posición del servicio y llegada estimada | [Datos](explanation/features/ubicacion/data.md) · [Estados](explanation/features/ubicacion/states.md) · [Flujos](explanation/features/ubicacion/flows.md) |
| [Asistente](explanation/features/asistente/README.md) | Chat del pasajero sobre viajes | [Datos](explanation/features/asistente/data.md) · [Flujos](explanation/features/asistente/flows.md) |

### Seguridad

- [Clasificación de datos](explanation/security/data-classification.md): qué datos se guardan y su sensibilidad.

### Decisiones (ADR)

| ADR | Título | Estado |
| --- | --- | --- |
| [0001](explanation/adr/0001-api-en-capas-con-interfaces.md) | API en capas con interfaces y DTO propios | accepted |
| [0002](explanation/adr/0002-esquema-con-migraciones-ef-core.md) | Esquema con migraciones de EF Core y SQL versionado | accepted |
| [0003](explanation/adr/0003-mercado-pago-orders-en-test.md) | Pagos con Mercado Pago (Orders API) solo en TEST | accepted |
| [0004](explanation/adr/0004-baja-logica-del-catalogo.md) | Baja lógica en el catálogo | accepted |
| [0005](explanation/adr/0005-jwt-sin-estado.md) | JWT sin estado y contraseñas con hash | accepted |
| [0006](explanation/adr/0006-hold-de-15-minutos.md) | Hold de 15 minutos para el asiento | accepted |
| [0007](explanation/adr/0007-tickets-anulados-por-devolucion.md) | Los tickets de un pago devuelto quedan anulados | accepted |
| [0008](explanation/adr/0008-rol-unico-por-usuario.md) | Un solo rol por usuario | accepted |
| [0009](explanation/adr/0009-qr-opaco-y-consumo-atomico.md) | QR opaco y consumo atómico | accepted |
| [0010](explanation/adr/0010-despliegue-en-railway.md) | Despliegue de la demo en Railway, capa gratuita | accepted |
| [0011](explanation/adr/0011-bibliotecas-de-mapas.md) | Bibliotecas de mapas en Web y Mobile | accepted |
| [0012](explanation/adr/0012-retiro-de-consultas-administrativas.md) | Retiro de las consultas administrativas de lectura | accepted |

## Archivo

Documentos históricos; no describen necesariamente el comportamiento actual.

- [Sesión a través de reinicios](archive/api-session-durability-checks.md)
- [Pasajero ficticio de demo](archive/demo-passenger-setup.md)

## Mantener estos documentos

- **Front matter:** `title`; `owner` (quién responde, `TBD` si no se sabe); `sources` (código que describe: un cambio ahí lo deja desactualizado); `verified` (commit en el que se contrastó por última vez); `status` (`current`, `stale` o `draft`).
- **`verified`:** actualizalo solo después de volver a contrastar el documento con sus `sources` (`git rev-parse --short HEAD`).
- **Generados:** regenerá [openapi.json](reference/openapi.json) con los pasos de [configuración](reference/configuration.md#regenerar-openapijson).
- **Cambios:** actualizá el documento en el mismo PR que el código; no borres texto escrito por el equipo, marcalo como superado. Un ADR aceptado no se reescribe: se reemplaza con otro.
- **Mapa:** agregá acá cada documento nuevo.
