---
title: 0012 — Retiro de las consultas administrativas de lectura
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Controllers/**
  - src/Api/API-Berruti/API-Berruti/Repositories/Administration/AuditoriaCatalogoExtensions.cs
  - src/Web/Web-App/Web-App/Components/Pages/Admin/**
verified: 6422ca7
status: current
---

# 0012. Retiro de las consultas administrativas de lectura

- **Estado:** accepted
- **Fecha:** 2026-12-13 (registro de FIN-042, commit `9ab60a7`)
- **Decisores:** La fuente no nombra quién decidió el retiro. FIN-042 la registró Enzo; la revisión cruzada la confirmó Diego el 2026-12-14 ([backlog](../../tasks.json))
- **Afecta:** administración (API y Web)

## Contexto

MVP-007 había agregado pantallas de lectura de pagos TEST, validaciones registradas e historial de auditoría.

## Decisión

Se quitan esas pantallas y sus endpoints. Se conservan las escrituras de auditoría (con actor y fecha), la entidad, el esquema, las migraciones y las validaciones del cobrador.

## Alternativas consideradas

Las fuentes no registran alternativas.

## Consecuencias

- La auditoría se sigue escribiendo, pero la aplicación ya no la muestra.

> Inferido: para consultarla hay que acceder a la base.

- Las pruebas `MySql*` contra MySQL real posteriores al retiro están pendientes ([informe](../../project-report.md#fin-042--retiro-de-consultas-administrativas)).

## En el código

- `src/Api/API-Berruti/API-Berruti/Controllers/` no expone rutas de consulta de pagos, validaciones ni auditoría.
- [`AuditoriaCatalogoExtensions.cs`](../../../src/Api/API-Berruti/API-Berruti/Repositories/Administration/AuditoriaCatalogoExtensions.cs): `GuardarConAuditoriaAsync` y `AgregarAuditoria`.

## Preguntas abiertas

- ¿Quién decidió el retiro y por qué? (owner: TBD)
