---
title: 0001 — API en capas con interfaces y DTO propios
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Program.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/**
  - src/Api/API-Berruti/API-Berruti/Services/**
  - src/Api/API-Berruti/API-Berruti/Repositories/**
  - src/Api/API-Berruti/API-Berruti/DTOs/**
verified: 6422ca7
status: current
---

# 0001. API en capas con interfaces y DTO propios

- **Estado:** accepted
- **Fecha:** 2026-10-28 (primer commit que registra la exigencia, `91e8d2c`; la fuente no fecha la decisión)
- **Decisores:** «el usuario», según [contratos de autenticación](../../reference/auth-contracts.md#reglas-que-se-conservan); la fuente no lo nombra
- **Afecta:** API

## Contexto

La API concentra las reglas de negocio y la persistencia que consumen Web y Mobile. La [skill de Blazor y API](../../../.agents/skills/ctc-dda-blazor/SKILL.md) pide conservar la cadena de capas y no introducir repositorios genéricos.

## Decisión

Las solicitudes siguen Controller → Service → Repository → `DbContext` de EF Core. Cada Service y Repository tiene su propia interfaz y los consumidores y la DI dependen de ella. No hay repositorio genérico. Los DTO son clases separadas de las entidades ([informe §4](../../project-report.md#4-solución-y-decisiones-tecnológicas)).

## Alternativas consideradas

El repositorio genérico se descarta de forma explícita; las fuentes no registran el motivo. No registran otras alternativas.

## Consecuencias

> Inferido: la separación permite probar Services y Controllers contra repositorios sustitutos sin MySQL; el costo es una interfaz y un registro de DI por cada clase.

## En el código

- [`Program.cs`](../../../src/Api/API-Berruti/API-Berruti/Program.cs) registra los pares interfaz/implementación (por ejemplo, `IPagosService`/`PagosService` e `IPagosRepository`/`PagosRepository`).
- [`ConfiguracionAutenticacion.cs`](../../../src/Api/API-Berruti/API-Berruti/Security/Authentication/ConfiguracionAutenticacion.cs) (`ConfiguracionAutenticacion`) registra `BerrutiDbContext` y los pares de autenticación.
- En `Controllers/` y `Services/` no hay referencias a `BerrutiDbContext`.
