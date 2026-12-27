---
title: Catálogo y oferta de servicios — datos
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Data/BerrutiDbContext.cs
  - src/Api/API-Berruti/API-Berruti/Models/Catalogo/**
  - src/Api/API-Berruti/API-Berruti/Models/Operational/Parada.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/ParadaSalida.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/Tramo.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/Servicio.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/Salida.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/Tarifa.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/Vehiculo.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/AsientoSalida.cs
  - src/Api/API-Berruti/API-Berruti/Models/Operational/PoliticaAsiento.cs
  - src/Api/API-Berruti/API-Berruti/Services/Catalogo/TarifasEstimadas.cs
  - src/Api/API-Berruti/API-Berruti/Services/Operational/TarifasService.cs
verified: 6422ca7
status: current
---

# Datos de catálogo y oferta

Fuente: `Data/BerrutiDbContext.cs`. La ocupación (`hold_asiento`, tramos vendidos) se documenta en [compra y pagos](../compra-y-pagos/data.md); `usuario` en [cuentas y acceso](../cuentas-y-acceso/data.md); `cobrador_servicio` y `posicion_recibida` en [ubicación](../ubicacion/data.md).

## Horario publicado

```mermaid
erDiagram
    bloque_horario ||--o{ ruta : contiene
    bloque_horario |o--o{ excepcion_calendario : limita
    ruta ||--o{ parada_ruta : recorre
    parada ||--o{ parada_ruta : ubica
    ruta ||--o{ salida_catalogo : publica
    salida_catalogo ||--o{ hora_salida : tiene
    vehiculo |o--o{ ruta : opera
    feriado {
        date fecha PK
    }
```

## Oferta operativa

```mermaid
erDiagram
    parada ||--o{ tramo : origen_y_destino
    tramo ||--o{ tarifa : cuesta
    tramo ||--o{ servicio : vende
    salida_catalogo |o--o{ salida : origina
    salida_catalogo |o--o{ servicio : origina
    vehiculo |o--o{ salida : asignado
    salida ||--o{ parada_salida : recorre
    parada ||--o{ parada_salida : ubica
    salida ||--o{ asiento_salida : inventaria
    salida |o--o{ servicio : agrupa
    parada_salida |o--o{ servicio : embarque_y_desembarque
```

## Diccionario

«Escribe» nombra al único o principal escritor. «Generación» es `GeneracionServiciosService`; «ABM» es el service administrativo correspondiente. Salvo `salida_id` (`SA-`), `vehiculo_id` (`VE-`) y los de usuario, los identificadores de estas tablas son GUID en texto de 36 caracteres.

| Entidad.campo | Tipo | Significado y valores válidos | Escribe |
| --- | --- | --- | --- |
| `bloque_horario.clave`, `nombre`, `empresa` | varchar 16/100/100 | `clave` única, también entre bajas | ABM de catálogo, seed |
| `bloque_horario.vigente_desde`, `vigente_hasta` | date nulo | Vigencia inclusiva; nulo = sin límite | ídem |
| `bloque_horario.fuente_url` | varchar 200 | Publicación transcripta; puede ser vacía | ídem |
| `bloque_horario.activo`, `ruta.activo`, `salida_catalogo.activo` | bool | Baja lógica, ver [estados](states.md) | ABM de catálogo |
| `ruta.bloque_id`, `clave`, `familia`, `nombre` | FK, varchar 16/100/100 | Ruta dirigida; `clave` única | ABM, seed |
| `ruta.vehiculo_id` | FK nula | Vehículo con el que se genera | Solo el seed (`VehiculosPorRuta`); ver hallazgos 1 y 2 |
| `parada_ruta.ruta_id`, `orden`, `parada_id` | PK (ruta, orden) | Orden ≥ 1, local a la ruta; no repite parada consecutiva | ABM, seed |
| `salida_catalogo.dias` | enum texto | `LunesAViernes`, `Sabados`, `DomingosYFeriados`, `LunesASabado`, `LunesYViernes` | ABM, seed |
| `salida_catalogo.codigos`, `nota` | varchar 16/200 nulos | Leyenda del horario publicado | ídem |
| `hora_salida.hora` | time(0) por (salida, orden) | Hora local de Uruguay, creciente; paradas sin hora no tienen fila | ídem |
| `hora_salida.estimada` | bool | Calculada por `EstimadorHoras`, no publicada | Seed; el ABM guarda lo que recibe |
| `feriado.fecha`, `nombre` | date PK, varchar 100 | Un año sin feriados no ofrece salidas | ABM, seeds |
| `excepcion_calendario.bloque_id` | FK nula | Nulo = todos los bloques | ABM, seeds |
| `excepcion_calendario.desde`, `hasta`, `tipo`, `motivo` | date, date, enum, varchar 200 | `hasta >= desde`; `SinServicio` o `ConsultarAgencia` | ídem |
| `parada.nombre` | varchar 100 | Obligatorio | ABM de paradas, seeds |
| `parada.latitud`, `longitud` | decimal(9,6) nulos | Grados; el ABM las exige | ídem |
| `tramo.origen_id`, `destino_id` | FK | Distintos (regla del service) | ABM de tramos, generación |
| `servicio.tramo_id`, `salida`, `llegada` | FK, datetime(6) | Hora local sin UTC; `llegada > salida` | ABM de servicios, generación |
| `servicio.capacidad` | int | ≥ 1 en el ABM; en generados, asientos del vehículo. Sin asientos numerados es el cupo de venta (FIN-048) | ídem; reasignación de vehículo |
| `servicio.politica_asiento` | enum texto | `SinAsiento` o `AsignacionAutomatica` | ídem |
| `servicio.salida_catalogo_id` | FK nula | Nulo en servicios manuales; único con (tramo, salida) | Generación |
| `servicio.salida_id`, `orden_embarque`, `orden_desembarque` | FK y ints nulos | Ambos órdenes nulos, o embarque < desembarque con salida | Generación, demo |
| `salida.salida_id` | varchar 8 | `SA-1` a `SA-50000` (contador `SA-`) | Generación, demo |
| `salida.fecha`, `vehiculo_id`, `salida_catalogo_id` | date, FK, FK nula | Única por (salida de catálogo, fecha) | Generación; vehículo: `SalidasRepository` |
| `parada_salida.salida_id`, `orden`, `parada_id` | PK (salida, orden) | Copia de la ruta al generar, incluye paradas sin hora | Generación, demo |
| `asiento_salida.salida_id`, `numero_asiento` | PK | Número ≥ 1 según el plano | Generación, demo, reasignación |
| `vehiculo.vehiculo_id`, `nombre`, `cantidad_asientos` | `VE-n`, varchar 100, int | 22, 28, 42 o 46; datos académicos de la migración | Migración (`HasData`) |
| `vehiculo.maximo_parados` | int, 0 a 50 | Parados por segmento en cada salida con ese modelo; 0 = no se venden (FIN-048) | `SalidasRepository`, auditado |
| `tarifa.tramo_id`, `importe` | FK, decimal(18,2) | Ver reglas de dinero | ABM de tarifas, generación, demo |
| `tarifa.vigente_desde`, `vigente_hasta` | date | Inclusivas | ídem |
| `tarifa.estimada` | bool | Precio calculado, no confirmado | Generación (`true`); editarla la pone en `false` |

## Asientos

Planos académicos 2+2 (`PlanosAsientos.Construir`): numeración por fila, ventanilla izquierda, pasillo izquierdo, pasillo derecho, ventanilla derecha. Si no es múltiplo de 4, la última fila solo tiene el lado izquierdo. No hay plano por defecto.

## Reglas de dinero

- **Moneda:** UYU. `tarifa` no tiene columna de moneda; la constante aparece al cotizar y pagar (`CotizacionesCompraService`, `ck_pago_moneda`).
- **Tarifa manual:** de 0 a 9999999999999999.99, hasta 2 decimales. No se redondea: con más decimales se rechaza (`TarifasService.ValidarAsync`). El pago admite un máximo menor, 99999999.99 (`ReglasInicioPago`).
- **Tarifa estimada** (`TarifasEstimadas.Importe`): `max(1, round(minutos × tasa))` en pesos enteros, mitad hacia arriba (`MidpointRounding.AwayFromZero`). La tasa sale de las tarifas y duraciones del escenario demo (350 UYU / 105 min). Los minutos son la mediana inferior de todo el catálogo activo para ese par de paradas.
- La generación no pisa ni superpone una tarifa no estimada; repetirla solo cubre días sin tarifa estimada.
- Total y cuotas por tramo: [reglas de dinero de compra](../compra-y-pagos/data.md).

## Retención

TBD (owner: equipo). No se encontró purga de salidas, servicios ni tarifas pasados.
