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

- [ ] **T1 — Mostrar y explicar la identificación académica** en Web, Mobile y el tutorial; actualizar evidencia de MVP-008 sin alterar otros ítems.

## Criterios de aceptación

- [ ] Ambas interfaces muestran el mismo texto: “Proyecto académico. Datos de demostración ficticios y pagos en modo TEST; no representa la operación oficial de la empresa.”
- [ ] El aviso no altera ni contradice la atribución actual de horarios publicados en el footer Web.
- [ ] El tutorial explica el alcance del aviso y no afirma que se hayan probado recorridos completos.
- [ ] Solo MVP-008 cambia de estado y evidencia; su `id`, `createdAt`, dependencias, criterios y campos de finalización se conservan; `completedAt` y `completedBy` permanecen `null`.
- [ ] Las verificaciones autorizadas pasan y el diff queda dentro del límite de líneas y archivos.

## Verificación

- Excepción test-first: cambio pasivo de texto/layout; no hay una prueba determinista runnable existente que produzca una RED significativa.
- `dotnet build src/Web/Web-App/Web-App/Web-App.csproj --nologo`: falló la restauración con `NU1301`; la conexión a `api.nuget.org:443` fue rechazada por permisos de socket.
- `npm run typecheck` en `src/Mobile`: falló porque no están instalados módulos como `expo-router`, `expo-camera` y `lucide-react-native`.
- `git diff --check`: PASS. Lectura estructural: PASS; JSON parseable y campos invariantes de MVP-008 revisados: PASS; cinco rutas autorizadas y 69 líneas agregadas/eliminadas en el commit de trabajo: PASS.
- Inspección visual manual de Web y Mobile queda pendiente si no hay un entorno ya configurado; no iniciar servicios ni base de datos.

## Progreso y siguiente paso

- Inicio: `2026-12-06T14:42:28-03:00` (hora del sistema).
- Base observada: `main` actualizado por fast-forward a `f0a6699`; no se modificaron otras ramas locales intencionalmente.
- Dependencia MVP-007: PRs #158–166 reportados por el orquestador como abiertos; por ello este ítem puede avanzar, pero no puede completarse mientras la dependencia no esté `done`.
- Build Web y typecheck Mobile: bloqueados por las causas de entorno indicadas arriba; no se ejecutaron instalaciones ni reintentos.
- Evaluación RDD del candidato committed contra `f0a6699`, según el padre: `risk=medium`, `review_due=false`, `review_due_reason=under_budget`. No se inició una revisión nativa.
- Readback estructural independiente del padre: sin hallazgos severos; confirma cinco rutas autorizadas, 70 líneas agregadas/eliminadas y árbol de trabajo limpio; las nueve referencias revisadas coinciden con remoto.
- Verificación visual manual y revisión cruzada: pendientes; no se afirma prueba visual ni ejecución E2E.
- Commit de trabajo: `880b452a3316a490cd10236152bab9a1bbca9d92` (`feat(ui): identify academic demo in web and mobile`); cinco archivos, 69 líneas agregadas/eliminadas.
- T1 sigue abierta porque las verificaciones autorizadas no pudieron completarse.
- Próximo paso: completar T1 y verificar el corte; luego continuar la integración y el recorrido E2E de MVP-008 cuando la dependencia MVP-007 esté terminada.
