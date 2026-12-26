---
name: ctc-ddm-mobile
description: "Trigger: React Native, TypeScript, Expo, NativeWind, Tailwind. Aplicar las convenciones móviles y los límites técnicos del proyecto."
license: Apache-2.0
metadata:
  author: "Equipo CTC"
  version: "1.0"
---

## Contrato de activación

Aplica al planificar, implementar, depurar o revisar móvil, Expo y estilos NativeWind/Tailwind. Lee `references/curso.md`. Para autenticación, tokens, almacenamiento de credenciales, HTTPS o manejo de 401/403, lee también `references/seguridad-api-movil.md`. El flujo y UX de `../ctc-project-conventions/SKILL.md` siguen siendo autoritativos; no vuelvas a activar esa skill desde aquí.

## Reglas obligatorias

- Prioriza requisitos y configuración real; informa conflictos. Conserva contratos, autenticación, QR y pagos exigidos.
- Atribuye evidencia a extractos NotebookLM aportados, no a lectura propia de los originales.
- Usa componentes nativos y estado tipado/inmutable; no ocultes errores con `any`.
- Respeta el sistema de estilos elegido: StyleSheet también fue enseñado; NativeWind no impone migración ni instalación.
- No impongas versiones del curso ni construyas clases dinámicas no verificadas. Usa alternativas con conjuntos literales completos.
- No agregues stores globales, animaciones, librerías ni dependencias por defecto; una dependencia transitiva no autoriza usarla.

## Puertas de decisión

| Situación | Acción |
| --- | --- |
| Patrón ya usado en el proyecto o descrito en las referencias | Usa el ejemplo mínimo compatible. |
| Dependencia nueva, o decisión de producto o diseño abierta | Explica la solución más simple y consulta a Diego antes de implementar lo dependiente. |
| Compatibilidad o comportamiento no verificado | Verifícalo antes de depender de él; no lo presentes como comprobado. |

## Pasos de ejecución

1. Inspecciona versiones, árbol de rutas y estilos actuales sin instalar paquetes.
2. Revisa las referencias pertinentes y las decisiones ya registradas.
3. Mantén el enfoque de navegación existente; elige props/estado local y utilidades o StyleSheet según el proyecto.
4. Consulta a Diego las dependencias nuevas y las decisiones abiertas; registra su aprobación y no la infieras.
5. Implementa el corte pequeño y valida con herramientas disponibles, declarando lo no probado.

## Contrato de salida

Informa archivos, estilos/navegación elegidos, aprobaciones, verificaciones, conflictos y pendientes; no afirma compatibilidad ni pruebas no ejecutadas.

## Referencias

- [Curso y límites](references/curso.md)
- [Seguridad en APIs móviles: material docente y límites](references/seguridad-api-movil.md)
- [Uso en Pi y Codex](../ctc-dda-blazor/references/uso-hosts.md)
