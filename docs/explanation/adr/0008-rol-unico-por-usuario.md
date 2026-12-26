---
title: 0008 — Un solo rol por usuario
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Data/BerrutiDbContext.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Administration/**
  - src/Api/API-Berruti/API-Berruti/Security/Authentication/EmisorJwt.cs
verified: 6422ca7
status: current
---

# 0008. Un solo rol por usuario

- **Estado:** accepted
- **Fecha:** 2026-11-25
- **Decisores:** Decisión registrada como «user decisions» en el [seguimiento de FIN-018](../../../odd/tasks/fin-018-rol-unico.md), L2; el [backlog](../../tasks.json) atribuye el pedido a Diego
- **Afecta:** autenticación, autorización y administración de usuarios

## Contexto

`usuario_rol` es una tabla puente y la sesión devolvía una lista de roles, por lo que el modelo permitía varios.

## Decisión

Cada usuario tiene exactamente un rol. Un índice único en `usuario_rol.usuario_id` lo impone y el contrato de sesión devuelve `rol` (texto) en lugar de `roles[]`. Un cobrador que quiera viajar usa otra cuenta de pasajero («Rol único y cuenta aparte», L12, 2026-11-29).

## Alternativas consideradas

La fuente registra las opciones elegidas («Se mantiene la tabla puente y se le agrega una restricción UNIQUE»; «Cambiar a rol (string único)»), sin detallar las descartadas.

## Consecuencias

- Contrato más claro, a costa de romper el anterior y ajustar Web, Mobile y pruebas.
- Una persona con dos funciones necesita dos cuentas.

## En el código

- [`BerrutiDbContext.cs`](../../../src/Api/API-Berruti/API-Berruti/Data/BerrutiDbContext.cs): índice `ux_usuario_rol_usuario_id`.
- [`EmisorJwt.cs`](../../../src/Api/API-Berruti/API-Berruti/Security/Authentication/EmisorJwt.cs): un único claim `ClaimTypes.Role`.
