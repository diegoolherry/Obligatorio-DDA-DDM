# MVP-008 — Identificación académica de la demo

## Objetivo

Agregar una identificación visible y consistente que distinga los datos ficticios y los pagos TEST de la operación oficial, en las interfaces Web y Mobile, y documentar su alcance en el primer arranque local.

## Problema y motivo

MVP-008 exige identificar los datos y mensajes de demostración como ficticios sin presentarlos como reglas operativas reales. El footer Web actual atribuye los horarios a una tabla publicada por la empresa; esa atribución debe conservarse y distinguirse del aviso académico.

## Alcance autorizado

- Web: aviso visible y persistente en el layout compartido.
- Mobile: aviso visible y persistente en el encabezado compartido.
- Documentación: aclarar en el tutorial de primer arranque qué identifica el aviso y qué no acredita.
- Backlog: pasar únicamente MVP-008 a `in_progress`, registrar hora real y evidencia pendiente; no marcarla `done`.
- Fuera de alcance: API, base de datos, configuración, rama MVP-007, otros ítems del backlog, publicación, PR y pruebas E2E.

## Ruta y entrega

- Ruta: delegada directa; el corte requiere dos cambios de UI no mecánicos y su documentación compartida.
- Rama autorizada: `feature/mvp-008-academic-demo-label`, creada desde `main` actualizado a `origin/main` (`f0a6699`).
- Unidad: un commit Conventional Commit con UI y documentación juntas; un segundo commit documental registra el SHA y resultado final sin autorreferencia en el commit de comportamiento.
- Entrega: `single-pr`, menos de 400 líneas agregadas más eliminadas; no crear PR ni push.
- Pronóstico: aproximadamente 100 líneas modificadas.

## Tareas

- [x] **T1 — Mostrar y explicar la identificación académica** en Web, Mobile y el tutorial; actualizar evidencia de MVP-008 sin alterar otros ítems.

## Criterios de aceptación

- [x] Ambas interfaces muestran el mismo texto: “Proyecto académico. Datos de demostración ficticios y pagos en modo TEST; no representa la operación oficial de la empresa.”
- [x] El aviso no altera ni contradice la atribución actual de horarios publicados en el footer Web.
- [x] El tutorial explica el alcance del aviso y no afirma que se hayan probado recorridos completos.
- [x] Solo MVP-008 cambia de estado y evidencia; su `id`, `createdAt`, dependencias, criterios y campos de finalización se conservan; `completedAt` y `completedBy` permanecen `null`.
- [x] Las verificaciones autorizadas pasan y el diff queda dentro del límite de líneas y archivos.

## Verificación

- Excepción test-first: cambio pasivo de texto/layout; no hay una prueba determinista runnable existente que produzca una RED significativa.
- `dotnet build src/Web/Web-App/Web-App/Web-App.csproj --nologo`: PASS, exit 0, cero advertencias y errores (11,54 s).
- `npm ci`: PASS, exit 0; el audit reportó 9 hallazgos preexistentes (1 crítico, 2 altos, 5 moderados y 1 bajo). No se modificaron dependencias.
- `npm run typecheck` en `src/Mobile`: PASS, exit 0 (`tsc --noEmit`).
- `git diff --check`, parseo JSON, invariantes del backlog y alcance de archivos: PASS. El readback estructural independiente no encontró hallazgos severos.
- Capturas aportadas por Enzo de Inicio/Ingreso Web en desktop y Buscar/Ingreso Mobile en teléfono, inspeccionadas visualmente por el padre: aviso idéntico, sin recorte ni superposición; controles y navegación visibles y footer preservado. Esto no equivale a ejecutar la app ni acredita una prueba E2E.
- No están verificados teclado, escalado de fuente, otros anchos, interacción por rol, flujos remotos ni compra/validación/consumo de abonos punta a punta.

## Progreso y siguiente paso

- Inicio: `2026-12-06T14:42:28-03:00` (hora del sistema).
- Base observada: `main` actualizado por fast-forward a `f0a6699`; no se modificaron otras ramas locales intencionalmente.
- Dependencia MVP-007: PRs #158–166 reportados por el orquestador como abiertos; por ello este ítem puede avanzar, pero no puede completarse mientras la dependencia no esté `done`.
- Evaluación RDD del candidato committed contra `f0a6699`, según el padre: `risk=medium`, `review_due=false`, `review_due_reason=under_budget`. No se inició una revisión nativa.
- Readback estructural independiente del padre (sobre `8c25ac7`): sin hallazgos severos; confirmó cinco rutas autorizadas, 70 líneas agregadas/eliminadas, árbol limpio y nueve referencias coincidentes con remoto. El seguimiento documental posterior no cambia el alcance y se mantiene bajo 400 líneas.
- Revisión visual del padre sobre cuatro capturas aportadas por Enzo (Inicio/Ingreso Web en desktop; Buscar/Ingreso Mobile en teléfono): el aviso se ve idéntico, sin recorte ni superposición, con controles/navegación visibles y footer preservado. Es inspección de capturas, no una interacción ejecutada por el agente.
- Quedan sin verificar teclado, escalado de fuente, otros anchos, estados por rol y los recorridos remotos/E2E. Los errores visibles por API sin configurar son esperables y no bloquean la etiqueta.
- La tarea T1 de etiqueta queda completada. MVP-008 permanece `in_progress`: faltan el recorrido E2E de compra/validación/abonos y roles, el cierre de MVP-007, la revisión cruzada de Diego y otros puntos de integración; consultar a Diego antes de retomar MySQL/JWT/auditoría pausados.
- Se preparará un único PR para este corte cuando lo decida el equipo; el título y cuerpo se entregan en el chat. No se creó PR ni se hizo push.
- Commit de trabajo: `880b452a3316a490cd10236152bab9a1bbca9d92` (`feat(ui): identify academic demo in web and mobile`); cinco archivos, 69 líneas agregadas/eliminadas.
- Próximo paso: el equipo crea/revisa el PR único de este corte; después completar la integración y los recorridos E2E de MVP-008 cuando la dependencia MVP-007 esté terminada, y obtener la revisión cruzada de Diego.
