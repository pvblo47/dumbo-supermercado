# Plan de implementación de Webpay Plus

## Punto de partida

En `feat/vista-revision-compra`, `GET /api/checkout/review` revisa el total y `POST /api/checkout/orders` registra el pedido y reserva stock por 15 minutos. La edición del carrito se bloquea durante la reserva. [Contrato actual](CONTRATOS_API.md) · [ERS, RF-006 y decisiones D05–D07](ERS.md#rf-006)

## Orden de implementación

La rama local contiene el cliente REST de integración, el inicio persistente, el retorno y la conciliación, el comprobante y la conexión con Angular. El inicio queda deshabilitado por defecto hasta configurar y probar el ambiente de integración.

1. **Inicio del pago.** Configurar Webpay Plus en integración y guardar credenciales fuera del repositorio. Reutilizar el pedido reservado, verificar dueño, cuenta activa y vigencia, y persistir el estado de inicio antes de llamar a Transbank. Usar el total del pedido y una referencia única. Guardar el token de Transbank antes de entregarle al frontend el destino del formulario. Proteger los reintentos contra una segunda transacción y mantener las llamadas externas fuera de las transacciones SQL.
2. **Retorno y resultado.** Recibir el retorno de Webpay en la API, asociarlo con el pedido y verificar el resultado directamente con Transbank. Aceptar la aprobación solo si `response_code` es `0`, el estado es `AUTHORIZED` y el monto y la orden coinciden. En una sola transacción, marcar el pedido pagado, consumir la reserva, descontar stock, vaciar el carrito y encolar el comprobante. Repetir el retorno debe devolver el mismo resultado.
3. **Rechazo y conciliación.** Ante rechazo, aborto o caducidad confirmados, liberar la reserva y conservar el carrito. Ante un resultado incierto, mantener la retención y el bloqueo, consultar nuevamente según D05 y registrar para revisión las incidencias que sigan abiertas tras 24 horas. Persistir el próximo intento para recuperarlo después de un reinicio. Cubrir también el caso de aprobación tardía previsto en D05.
4. **Conexión con Angular.** Reutilizar «Datos y pago», mostrar el modal con el monto, habilitar el envío al formulario alojado y presentar «Confirmación» con el comprobante o el estado correspondiente. Pulir el diseño después de validar el recorrido completo. Enviar el comprobante con el mecanismo de correo y reintentos de D06.

## Verificación y despliegue

- Las pruebas locales usan PostgreSQL desechable y respuestas simuladas de Transbank. Cubren el retorno concurrente, rechazo, verificación después de una falla de red, plazo de conciliación, aprobación tardía, incidencia por falta de stock y reintento de correo. Falta probar el recorrido por el formulario de Transbank en su ambiente de integración con la URL del notebook.
- En el notebook, generar y comprobar la restauración de un respaldo actualizado antes de migrar. La réplica de PostgreSQL sigue pendiente como tarea de infraestructura del Hito 3.
- Aplicar en orden las migraciones pendientes, incluidas `AgregarStockMinimo` si aún falta, `CrearPedidosYReservas`, `PrepararInicioWebpay` y `CompletarFlujoWebpay`. Las tres últimas agregan pedidos, la referencia de Webpay y su ciclo de vida y comprobante. Validar el historial y los permisos antes de actualizar la imagen de la API. [Guía de migraciones](GUIA_TECNICA.md#modelo-y-migraciones) · [Despliegue en VM](DESPLIEGUE_VM.md)
- Verificar que `dumbo_app` pueda leer y registrar pedidos y líneas, actualizar pedidos y `products.stock`, borrar líneas del carrito y registrar y actualizar la cola de correo. Aplicar los permisos faltantes con el propietario de la base.
- Mantener `WEBPAY_ENABLE_START=false` en el `.env` hasta desplegar ambos servicios y confirmar el retorno HTTPS en el mismo host que usa el comprador, con ruta `/api/webpay/return`. Configurar `WEBPAY_COMMERCE_CODE`, `WEBPAY_API_KEY` y `WEBPAY_RETURN_URL` para el ambiente de integración. Configurar `RESEND_API_KEY` y `RESEND_FROM` si la prueba debe entregar el correo mediante Resend.
- Tras habilitarlo en el entorno de prueba, completar una compra aprobada, una rechazada y un abandono. Revisar comprobante, stock y carrito. El Administrador puede consultar y volver a verificar incidencias desde la API. Si se perdió la respuesta inicial y nunca se recibió token, la consulta REST de estado queda pendiente de revisión con la orden de compra en el portal de Transbank.

Para el usuario `dumbo_app` del notebook, los permisos nuevos del checkout se pueden otorgar después de migrar con el propietario de las tablas. Los permisos existentes de usuarios, carrito y correo siguen siendo necesarios.

```sql
GRANT SELECT, INSERT, UPDATE ON purchase_orders TO dumbo_app;
GRANT SELECT, INSERT ON purchase_order_lines TO dumbo_app;
GRANT UPDATE (stock) ON products TO dumbo_app;
-- Quitar productos y vaciar el carrito al confirmar el pago.
GRANT DELETE ON TABLE public.cart_items TO dumbo_app;
```

[Formulario oficial de integración Webpay Plus](https://proyecto-ejemplo-net.transbankdevelopers.cl/webpay-plus/create) · [Referencia oficial de la API REST](https://github.com/TransbankDevelopers/transbank-developers-docs/blob/master/referencia/webpay/README.md)
