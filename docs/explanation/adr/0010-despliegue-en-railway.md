---
title: 0010 — Despliegue de la demo en Railway, capa gratuita
owner: TBD
sources:
  - src/Api/API-Berruti/Dockerfile
  - src/Api/API-Berruti/railway.json
  - src/Web/Web-App/Dockerfile
  - src/Api/API-Berruti/API-Berruti/Data/InicializacionDespliegue.cs
  - src/Api/API-Berruti/API-Berruti/Data/EsperaBaseDormida.cs
  - src/Api/API-Berruti/API-Berruti/Security/Authentication/ConfiguracionAutenticacion.cs
  - src/Api/API-Berruti/API-Berruti/Security/Authentication/ConfiguracionProxy.cs
  - src/Web/Web-App/Web-App/Security/ConfiguracionProxy.cs
verified: 6422ca7
status: current
---

# 0010. Despliegue de la demo en Railway, capa gratuita

- **Estado:** accepted
- **Fecha:** 2026-12-06 (API y MySQL); 2026-12-12 (proxy de la Web)
- **Decisores:** Diego ([guía](../../how-to/deploy-railway.md)); el backlog informa la aprobación de Enzo sobre la plataforma (FIN-024)
- **Afecta:** despliegue de API, Web y base de datos

## Contexto

Había que publicar la demo académica con datos ficticios y pagos TEST. Antes el despliegue estaba fuera de alcance y FIN-005 exigía una autorización humana explícita.

## Decisión

API y MySQL administrada en Railway (plan gratuito), y la Web como servicio aparte. Los clientes apuntan a la URL pública por configuración. En Production la API rechaza `root`; un pre-deploy migra y siembra sin borrar. API y Web confían en los encabezados reenviados por el proxy solo en Production.

## Alternativas consideradas

El pedido inicial mencionaba «railway o algun otro», sin nombrar otras plataformas. Para el proxy de la Web, la lista explícita de IPs fail-closed (PR #217) se reemplazó porque Railway no publica IPs fijas de su proxy.

## Consecuencias

- Los servicios se duermen y el primer pedido tarda.
- El volumen de 0,5 GB acota los datos: la siembra 2027 en Railway llega a marzo (Diego, 2026-12-11; [informe §4](../../project-report.md#4-solución-y-decisiones-tecnológicas)).
- La Web usa memoria del proceso para circuitos y sesión: una sola réplica.
- Confiar en el proxy depende de que el contenedor sea alcanzable solo a través de él.

Límites y operación: [guía de despliegue](../../how-to/deploy-railway.md).

## En el código

- [`railway.json`](../../../src/Api/API-Berruti/railway.json): pre-deploy `--inicializar-despliegue`.
- [`ConfiguracionAutenticacion.cs`](../../../src/Api/API-Berruti/API-Berruti/Security/Authentication/ConfiguracionAutenticacion.cs): `ValidarConexion` rechaza `root` en Production.
- [`ConfiguracionProxy.cs`](../../../src/Api/API-Berruti/API-Berruti/Security/Authentication/ConfiguracionProxy.cs) y [`ConfiguracionProxy.cs (Web)`](../../../src/Web/Web-App/Web-App/Security/ConfiguracionProxy.cs).

## Preguntas abiertas

- ¿Alcanza el crédito mensual del plan gratuito? Pendiente de comprobar según el informe. (owner: TBD)
