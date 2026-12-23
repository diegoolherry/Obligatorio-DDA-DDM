---
title: 0002 — Esquema con migraciones de EF Core y SQL versionado
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Data/BerrutiDbContext.cs
  - src/Api/API-Berruti/API-Berruti/Data/Migrations/**
  - src/Api/API-Berruti/API-Berruti/Data/ReinicioLocal.cs
  - src/Api/API-Berruti/API-Berruti/Data/InicializacionDespliegue.cs
  - scripts/database/*.sql
verified: 6422ca7
status: current
---

# 0002. Esquema con migraciones de EF Core y SQL versionado

- **Estado:** accepted
- **Fecha:** 2026-11-09 (commit `17974b1`, que lo incorpora a `AGENTS.md`)
- **Decisores:** El equipo, según [AGENTS.md](../../../AGENTS.md); commit de Diego Olherry. La respuesta está citada sin nombre en el [seguimiento](../../../odd/tasks/local-db-migrations.md)
- **Afecta:** API, base de datos, despliegue

## Contexto

Las bases locales son descartables (solo datos ficticios) y el equipo quiere poder recrearlas sin pasos manuales en Workbench. La cita registrada: «Migraciones en EF Core, vimos los comandos, pero tmb queremos los scripts de sql para tenerlos en el repo y enzo lo pueda ver» ([seguimiento](../../../odd/tasks/local-db-migrations.md), S1).

## Decisión

El esquema se define con migraciones de EF Core y los datos de demostración con un seed reproducible. Cada migración se acompaña de su script SQL generado en `scripts/database/`, que no se edita a mano.

## Alternativas consideradas

El seguimiento registra que la base descartable reemplaza los pasos manuales en Workbench. No registra otras alternativas evaluadas.

## Consecuencias

- El equipo puede revisar el SQL de cada cambio; recrear una base es un comando ([guía](../../how-to/local-database-reset.md)).
- Una migración que falla puede dejar cambios parciales en MySQL (misma guía).
- En `scripts/database/` conviven scripts manuales e históricos con los generados.

## En el código

- [`BerrutiDbContext.cs`](../../../src/Api/API-Berruti/API-Berruti/Data/BerrutiDbContext.cs) y `src/Api/API-Berruti/API-Berruti/Data/Migrations/`.
- [`ReinicioLocal.cs`](../../../src/Api/API-Berruti/API-Berruti/Data/ReinicioLocal.cs) (reinicio local) y [`InicializacionDespliegue.cs`](../../../src/Api/API-Berruti/API-Berruti/Data/InicializacionDespliegue.cs) (`MigrateAsync` en el pre-deploy).
