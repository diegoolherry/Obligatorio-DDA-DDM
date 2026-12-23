---
title: Contenedores (C4 nivel 2)
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Program.cs
  - src/Api/API-Berruti/API-Berruti/*.csproj
  - src/Api/API-Berruti/API-Berruti/Security/**
  - src/Web/Web-App/Web-App/Program.cs
  - src/Web/Web-App/Web-App/*.csproj
  - src/Mobile/package.json
  - src/Mobile/src/context/**
verified: 6422ca7
status: current
---

# Contenedores

Unidades desplegables y almacenes de datos del [sistema](c4-context.md). Dónde corre cada una está en [despliegue](deployment.md).

```mermaid
flowchart LR
    navegador(["Navegador"])
    telefono(["Usuario de teléfono"])
    subgraph berruti["Sistema Berruti"]
        web["Web<br/>Blazor InteractiveServer, .NET 10"]
        mobile["Mobile<br/>Expo, React Native"]
        cache[("Caché de tickets<br/>AsyncStorage")]
        api["API<br/>ASP.NET Core, .NET 10"]
        db[("Base de datos<br/>MySQL")]
    end
    mp["Mercado Pago TEST"]
    ia["OpenRouter"]
    mapas["Proveedores de mapas"]
    navegador -->|"HTTPS y SignalR (WebSocket wss)"| web
    telefono -->|"Interfaz táctil"| mobile
    web -->|"HTTPS, JSON, Bearer JWT"| api
    mobile -->|"HTTPS, JSON, Bearer JWT"| api
    mobile -->|"API local del dispositivo"| cache
    api -->|"Protocolo MySQL sobre TCP"| db
    api -->|"HTTPS, REST/JSON"| mp
    api -->|"HTTPS, REST/JSON"| ia
    navegador -->|"HTTPS: teselas"| mapas
    mobile -->|"HTTPS: SDK de mapas"| mapas
    navegador -->|"HTTPS: checkout"| mp
    mobile -->|"HTTPS: checkout en navegador externo"| mp
```

El token Bearer solo acompaña las operaciones con sesión; la búsqueda pública es anónima.

| Contenedor | Tecnología | Responsabilidad | Código | Se despliega como |
| --- | --- | --- | --- | --- |
| Web | Blazor Web App `InteractiveServer` | Interfaz para visitante, pasajero y administrador; guarda la sesión en memoria del circuito | `src/Web/Web-App/` | Servicio Docker en Railway |
| Mobile | Expo, React Native, TypeScript, Expo Router | Interfaz para visitante, pasajero y cobrador | `src/Mobile/` | APK de prueba con EAS Build |
| Caché de tickets | `AsyncStorage` | Copia local de los tickets; se limpia al cambiar la sesión | `src/Mobile/src/services/Tickets/TicketsCache.ts` | Dentro de la app |
| API | ASP.NET Core con controladores, EF Core | Reglas de negocio, autenticación JWT, integraciones | `src/Api/API-Berruti/` | Servicio Docker en Railway |
| Base de datos | MySQL, proveedor `MySql.EntityFrameworkCore` | Persistencia; esquema por migraciones | `src/Api/API-Berruti/API-Berruti/Data/` | MySQL administrada en Railway |

La Web y Mobile no comparten biblioteca con la API: cada uno define sus modelos ([contratos](../../reference/auth-contracts.md)). La Web llama a la API desde su servidor, no desde el navegador (`HttpClient` registrado en `Program.cs`). Los endpoints están en la [referencia de la API](../../reference/api.md) y las capas internas en el [informe, §4](../../project-report.md#4-solución-y-decisiones-tecnológicas).

## Preguntas abiertas

- (owner: TBD) ¿La conexión entre la API y MySQL en Railway debe exigir TLS? `ConfiguracionAutenticacion.ValidarConexion` no fija un modo SSL.
- (owner: TBD) `WeatherForecastController` sigue expuesto sin autenticación: ¿se retira la plantilla?
