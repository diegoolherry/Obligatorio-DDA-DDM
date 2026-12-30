# Vender un pasaje en el mostrador

Para la cuenta con rol `Vendedor` y agencia asignada (la da de alta la administración). Se cobra solo en efectivo y el precio lo calcula el servidor.

## Vender

1. Ingresá en la Web. La cuenta de vendedor abre **Mostrador**.
2. Elegí origen, destino y fecha, tocá **Buscar** y después **Elegir** en el viaje.
3. Si el servicio tiene asientos numerados, podés tocar uno. Si no elegís, lo asigna el servidor.
4. Nombre y contacto son opcionales. No se imprimen en el ticket.
5. Cobrá el **Total a cobrar** y tocá **Cobré $ … en efectivo, confirmar venta**.
6. La venta existe cuando aparece «Venta CO-… registrada». Tocá **Imprimir tickets**.
7. Tocá **Nueva venta** para el pasajero siguiente.

## Cuando no quedan asientos

Aparece el aviso **Va parado** con los tramos. Antes de cobrar, decile al pasajero que no hay asientos disponibles y que le toca ir parado. Marcá **Ya le avisé que va parado y acepta** solo si aceptó. Paga lo mismo y su ticket dice «Va parado».

## Si algo sale mal

| Lo que ves | Qué hacer |
| --- | --- |
| «No sabemos si la venta se registró» | No cobres de nuevo ni empieces otra. Tocá **Reintentar la misma venta**: no se duplica. Sigue apareciendo mientras un reintento no aclare qué pasó. |
| «No se vendió: otra operación estaba usando los mismos datos» | Tocá **Reintentar la misma venta**, sin cobrar de nuevo. |
| «El importe cambió de … a …» | No se vendió. Avisá el importe nuevo, ajustá el efectivo, marcá la confirmación y volvé a confirmar. |
| «Ese lugar ya no está disponible» | No se vendió. Elegí otro asiento y confirmá. |
| «No quedan lugares para este viaje» | No se vendió. Devolvé el efectivo u ofrecé otro viaje. |
| «El servicio ya salió» | No se vendió. Elegí otro viaje. |
| «Necesitás ingresar» | Volvé a ingresar con la misma cuenta. Si quedó una venta sin confirmar, reintentala. |

**No recargues ni cierres la pestaña con una venta sin confirmar.** El navegador pregunta antes, en cualquier página de la Web, también si venció la sesión o ingresó otra cuenta en la misma pestaña. Si la recargás, la Web ya no puede reintentarla ni saber su número: pedile a la administración que revise antes de cobrar o vender de nuevo.

## Imprimir y reimprimir

- Sale un ticket por tramo, con su QR y la leyenda «No es un comprobante fiscal».
- Sirve para rollo de 80 mm y para A4. En el diálogo de impresión elegí el papel, escala 100 % y desactivá «Encabezados y pies de página».
- Para reimprimir, tocá **Reimprimir una venta** y escribí el número (por ejemplo `CO-12`). El QR es el mismo y sigue siendo de un solo uso.

La administración puede abrir y reimprimir cualquier venta en **Ventas de mostrador**, pero no vender.

El contrato HTTP está en la [referencia de la API](../reference/api.md#venta-en-efectivo-fin-045-02).
