---
name: ctc-dda-blazor
description: "Trigger: Blazor, C#, API, Razor, EF Core. Aplicar las convenciones de capas, estilo y límites técnicos del proyecto."
license: Apache-2.0
metadata:
  author: "Equipo CTC"
  version: "1.0"
---

## Contrato de activación

Aplica al planificar, implementar, depurar o revisar Blazor/C#/API. Lee `references/curso.md` antes de decidir. Para IDs string prefijados y generación con `Substring`/`Max + 1`, consulta también `references/prefixed-string-ids.md`. Para autenticación, autorización, roles, JWT, 401/403 o contraseñas, consulta `references/jwt-roles.md` y respeta la decisión del proyecto descrita allí (JWT sin estado, 7 días, contrato de ingreso propio). Para el asistente de IA, OpenRouter o chat, consulta `references/chatbot-openrouter.md`; para mapas o coordenadas en Blazor, `references/mapas-leaflet.md`. El flujo y UX de `../ctc-project-conventions/SKILL.md` siguen siendo autoritativos; no vuelvas a activar esa skill desde aquí.

## Reglas obligatorias

- Prioriza consigna, requisitos y configuración real; informa conflictos con los ejemplos del curso.
- Distingue extractos NotebookLM, fragmentos pegados por el usuario y código inspeccionado en repositorios. Atribuye la condición de ejemplo docente al reporte del usuario; conserva enlaces fijados a commit cuando la fuente sea un repositorio y no atribuyas esos commits a fragmentos sin versión.
- Conserva DTO, autorización, QR y pagos exigidos. No confundas ausencia de evidencia docente con permiso para omitir requisitos.
- No introduzcas repositorios genéricos, AutoMapper, frameworks de middleware ni dependencias por defecto.
- Distingue eventos, copias de objetos e IDs locales de persistencia real; aplica los límites de la referencia.
- Para excepciones de API, aplica «Excepciones: ejemplo Equipment aportado» en `references/curso.md`: Service valida y lanza; Controller traduce los casos esperados según su significado y contrato. No impongas `finally` ni conviertas toda `InvalidOperationException` en conflicto HTTP.

## Puertas de decisión

| Situación | Acción |
| --- | --- |
| Patrón ya usado en el proyecto o descrito en las referencias | Usa el patrón mínimo compatible. |
| Dependencia nueva, o decisión de producto o diseño abierta | Explica la solución más simple y consulta a Diego antes de implementar lo dependiente. |
| Compatibilidad o comportamiento no verificado | Verifícalo antes de depender de él; no lo presentes como comprobado. |

## Pasos de ejecución

1. Inspecciona configuración .NET, modo Blazor, proveedor EF y código cercano.
2. Revisa las referencias pertinentes y las decisiones ya registradas.
3. Define página/componente, modelo y servicio; conserva la cadena Controller → Service → Repository → DbContext cuando corresponda.
4. Consulta a Diego las dependencias nuevas y las decisiones abiertas; registra su aprobación y no la infieras.
5. Valida el corte pequeño con las comprobaciones disponibles del proyecto.

## Contrato de salida

Informa archivos, decisiones aprobadas, conflictos, verificaciones y pendientes. Nunca presentes compatibilidad o pruebas no ejecutadas como resultados.

## Referencias

- [Curso y límites](references/curso.md)
- [IDs string prefijados: ejemplo docente y límites](references/prefixed-string-ids.md)
- [JWT, roles y Postman: material docente y límites](references/jwt-roles.md)
- [Chatbot con IA (OpenRouter): material docente y límites](references/chatbot-openrouter.md)
- [Mapas en Blazor con LeafletForBlazor: decisión y límites](references/mapas-leaflet.md)
- [Uso en Pi y Codex](references/uso-hosts.md)
