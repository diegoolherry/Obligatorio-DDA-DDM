---
title: 0004 — Baja lógica en el catálogo
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Services/Catalogo/CatalogoAdministracionService.cs
  - src/Api/API-Berruti/API-Berruti/Services/Catalogo/CatalogoActivo.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Catalogo/CatalogoAdministracionRepository.cs
verified: 6422ca7
status: current
---

# 0004. Baja lógica en el catálogo

- **Estado:** accepted
- **Fecha:** 2026-11-17
- **Decisores:** Diego ([API, política de baja](../../reference/api.md#administración-del-catálogo-fin-008); FIN-008 en el [backlog](../../tasks.json))
- **Afecta:** catálogo (API y Web de administración)

## Contexto

El catálogo genera `Servicio` fechados. El criterio de FIN-008 impide eliminar un elemento con servicios que dependan de él sin una política acordada antes de implementarlo.

## Decisión

Bloques, rutas y salidas se dan de baja con `activo = 0`: dejan de aparecer y de generar servicios, y los ya generados se conservan. Feriados y excepciones se eliminan de verdad, porque ningún servicio depende de ellos.

## Alternativas consideradas

Las fuentes no registran alternativas.

## Consecuencias

- No se pierden los servicios ya generados.
- Cada lectura del catálogo tiene que filtrar los inactivos.

## En el código

- [`CatalogoActivo.cs`](../../../src/Api/API-Berruti/API-Berruti/Services/Catalogo/CatalogoActivo.cs): `CatalogoActivo.Filtrar`.
- [`CatalogoAdministracionService.cs`](../../../src/Api/API-Berruti/API-Berruti/Services/Catalogo/CatalogoAdministracionService.cs) guarda la baja con `Activo = false`.
- [`CatalogoAdministracionRepository.cs`](../../../src/Api/API-Berruti/API-Berruti/Repositories/Catalogo/CatalogoAdministracionRepository.cs) borra feriados y excepciones con `ExecuteDeleteAsync`.
- La decisión cubre el catálogo; no describe las bajas de paradas, tramos, servicios ni tarifas operativas.
