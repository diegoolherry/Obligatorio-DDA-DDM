# Mapas en Blazor con LeafletForBlazor: decisión y límites

## Fuente y alcance

- [LeafletForBlazor en NuGet](https://www.nuget.org/packages/LeafletForBlazor), aportado por el usuario el 2026-12-03.
- No hay evidencia docente de mapas en Blazor: ninguna presentación, video ni ejemplo del curso inspeccionado los cubre. La categoría es **exigido por proyecto sin evidencia docente**.
- No se inspeccionó todavía el paquete: licencia, mantenimiento y compatibilidad con .NET 10 e InteractiveServer están **no verificados**.

## Decisión del proyecto

El equipo eligió LeafletForBlazor frente a Leaflet directo con JS interop (Diego, 2026-12-03, en el chat de trabajo; registro en [backlog](../../../../docs/tasks.json)). Lo usan:

| Tarea | Uso |
| --- | --- |
| `FIN-020` | Mapa con la última posición publicada del servicio en `/pasajero/ubicacion`. |
| `FIN-021` | Elegir con un clic la ubicación de una parada en la administración del catálogo; reutiliza el componente de `FIN-020`. |
| `FIN-029` | Mapa público de viajes en curso en `/` (`MapaViajes.razor`) con **OpenLayers.Blazor 2.6.0** (MIT) y ol 10.6.1 (BSD-2-Clause) copiado en `wwwroot/lib/ol`, no con LeafletForBlazor: la versión 4.2 guarda estado JS a nivel de módulo compartido entre mapas (`allItems`, grupos de capas), lo que mezcló marcadores con `FIN-020` al navegar dentro de la app. Decisión de Diego, 2026-12-09 (`odd/tasks/fin-029-mapa-inicio.md` L12). Categoría: exigido por proyecto sin evidencia docente. Atención: OpenLayers usa coordenadas `(longitud, latitud)`, al revés que LeafletForBlazor. |

`FIN-016` cubre el mapa en Mobile y elige su propia librería.

## Antes de implementar

1. Verificá licencia, fecha de la última versión y compatibilidad con .NET 10 e InteractiveServer, y anotalo en el PR de `FIN-020`. Si alguna falla, informá al equipo antes de seguir; la alternativa evaluada es Leaflet directo con `IJSRuntime`.
2. Encapsulá el paquete en un componente propio de la Web que reciba coordenadas por parámetro y emita la selección con `EventCallback`, siguiendo el patrón de componentes hijos del curso.
3. Las coordenadas viajan en DTO propios; la API valida rango (latitud −90 a 90, longitud −180 a 180) y no confía en el cliente.
4. Los tiles de OpenStreetMap requieren atribución visible en el mapa.
