# Contratos de la API

Esta guía describe lo que existe y lo que frontend y backend deben acordar antes de implementar. El contrato ejecutable actual se consulta en `/openapi/v1.json` con la API en Development.

## Rutas disponibles

| Método y ruta | Respuesta | Qué comprueba |
| --- | --- | --- |
| `GET /api/health` | 200 | Que la API puede responder; no requiere BD. |
| `GET /api/health/ready` | 200 o 503 | Que la API puede conectarse a PostgreSQL. |
| `GET /api/products` | 200 | Lista pública de productos. Devuelve `[]` cuando la tabla está vacía. |
| `GET /api/cart` | 200 | Lee el carrito del cliente autenticado. |
| `POST /api/cart/items` | 200, 400, 404 o 409 | Agrega unidades y valida el stock. |
| `PUT /api/cart/items/{productId}` | 200, 400, 404 o 409 | Reemplaza la cantidad de una línea y valida el stock. |
| `DELETE /api/cart/items/{productId}` | 200, 400 o 409 | Quita la línea y permite repetir la solicitud cuando el carrito se puede editar. |
| `GET /api/checkout/review` | 200, 401 o 403 | Revisa el carrito propio con el precio y el stock actuales para mostrar la confirmación de compra. |
| `POST /api/checkout/orders` | 200, 400, 401, 403 o 409 | Registra un pedido y reserva sus unidades durante 15 minutos. |
| `POST /api/checkout/orders/{orderId}/webpay` | 200, 401, 403, 404, 409 o 503 | Inicia o recupera el pago Webpay del pedido propio. |
| `GET /api/checkout/orders/{orderId}` | 200, 401, 403 o 404 | Consulta estado y líneas históricas del pedido propio. |
| `POST /api/checkout/orders/{orderId}/cancel` | 200, 401, 403 o 404 | Solicita la cancelación del pedido propio y devuelve su estado. |
| `GET` o `POST /api/webpay/return` | 303 | Procesa el retorno de Transbank y redirige a la tienda. |
| `GET /api/admin/payments/incidents` | 200, 401 o 403 | Lista las incidencias para un administrador. |
| `POST /api/admin/payments/incidents/{orderId}/review` | 200, 401, 403 o 404 | Consulta nuevamente el resultado de una incidencia en Transbank. |

Las rutas de carrito requieren una sesión de cliente. Los cuerpos, totales y errores están en el [contrato del carrito](CONTRATO_CARRITO.md).

`GET /api/cart` incluye `activeOrderId` cuando una reserva o pago en curso bloquea las modificaciones. El carrito muestra los productos y permite consultar el pedido mientras se resuelve.

### Revisión previa de compra · RF-006

`GET /api/checkout/review` requiere una sesión de cliente y se llama sin cuerpo. Devuelve 200 con `cart` (la misma estructura de `GET /api/cart`), `canProceed`, `issue`, `paymentEnabled` y `activeOrderId`. Si el carrito tiene productos y el stock es suficiente, `canProceed` es `true` e `issue` es `null`. La pantalla usa `cart.total` y `cart.currency` para presentar el monto vigente. `activeOrderId` permite volver a un pedido con reserva activa o un pago pendiente.

Si el carrito está vacío o algún producto perdió stock, `canProceed` es `false` y `issue` contiene `code` (`CART_EMPTY` o `INSUFFICIENT_STOCK`) y `message`. Cada línea conserva la cantidad del cliente y muestra el stock disponible en `availableStock`. Requiere autenticación (401 sin sesión, 403 con rol de personal).

La revisión es de solo lectura y descuenta de la disponibilidad las reservas vigentes de otros clientes.

### Pedido y reserva · RF-006

Una vez confirmado el monto, `POST /api/checkout/orders` acepta `{ "confirmedTotal": 7470 }` con la sesión del cliente. La API vuelve a calcular el total y validar el stock. Devuelve `{ "orderId": "…", "total": 7470, "reservedUntil": "…", "currency": "CLP" }`. Repetir la solicitud con el mismo total durante la reserva vigente devuelve el mismo pedido y vencimiento. Consultar la revisión tampoco extiende la reserva.

La API responde 409 con `CART_EMPTY`, `TOTAL_CHANGED`, `INSUFFICIENT_STOCK` o `RESERVATION_ACTIVE` según el caso. Un monto inválido en CLP devuelve 400 con `INVALID_PAYMENT_AMOUNT`. Durante la reserva vigente las mutaciones del carrito devuelven 409 `CART_LOCKED` y la eliminación de la cuenta devuelve 409 `PURCHASE_IN_PROGRESS`.

### Pago y comprobante · RF-006

`POST /api/checkout/orders/{orderId}/webpay` requiere una sesión de cliente y se llama sin cuerpo. Devuelve `{ "token": "…", "url": "https://webpay3gint.transbank.cl/webpayserver/initTransaction" }` para el envío de `token_ws` a la página alojada por Transbank. La API puede recuperar el mismo enlace dentro de su vigencia inicial. La tienda guarda el ID del pedido en la sesión del navegador al enviar el formulario para usar el enlace solo una vez en esa sesión. Devuelve `RESERVATION_EXPIRED` o `PAYMENT_PENDING` con 409, y `WEBPAY_UNAVAILABLE` con 503 si el inicio está deshabilitado.

El retorno localiza el pedido y consulta o confirma con Transbank. Responde 303 a `/compra/confirmacion/{orderId}` para un pedido localizado o a `/compra/revision` si no se pudo asociar. El retorno de salida añade `?salida=webpay` para contextualizar el mensaje. El estado del pago se lee de la API del pedido, disponible para su propietario autenticado. La respuesta contiene `orderId`, `status`, `total`, `currency`, `reservedUntil`, `paidAt`, `authorizationCode` y `lines`, con SKU, nombre, cantidad, precio unitario y total de cada línea. La interfaz muestra el comprobante cuando recibe `Paid`.

Al elegir «Anular compra» en Webpay, el retorno trae `TBK_TOKEN`, `TBK_ORDEN_COMPRA` y `TBK_ID_SESION`. La API coteja esos valores con el intento y consulta el estado directamente a Transbank. En integración, Webpay puede responder `INITIALIZED` tras anular. Con ese retorno explícito, monto y referencias válidos y evidencia de que el intento sigue sin autorización ni confirmación, Dumbo devuelve `Cancelled` y libera el carrito. Una salida genérica conserva la reserva si el estado sigue incierto. [Flujos de retorno de Webpay Plus](https://github.com/TransbankDevelopers/transbank-developers-docs/blob/master/documentacion/webpay-plus/README.md#resumen-de-flujos)

La API entrega `serverTime`, `webpayPaymentUntil`, `webpayResumeUntil` y `canCancel`. El contador usa una estimación de 10 minutos desde que Dumbo inicia Webpay en integración. El enlace para retomar usa la vigencia inicial de cinco minutos de Transbank y está limitado por la reserva. La conciliación consulta el estado bancario al terminar la ventana estimada y mantiene la reserva hasta obtener un resultado definitivo. [Documentación de Webpay Plus](https://github.com/TransbankDevelopers/transbank-developers-docs/blob/master/documentacion/webpay-plus/README.md)

`POST /api/checkout/orders/{orderId}/cancel` se llama sin cuerpo con la sesión del cliente. Antes de iniciar Webpay, la API cambia el estado a `Cancelled` y libera la reserva. Si el cliente vuelve desde Webpay sin completar el pago y solicita cancelar, Dumbo cierra el intento cuando Transbank lo reconoce como `INITIALIZED`, coinciden el monto y las referencias, y el intento carece de señales de autorización y de una solicitud de confirmación. La API deja el carrito editable, cierra el uso del enlace y sigue conciliando el pedido para detectar una aprobación tardía.

Una aprobación validada completa la compra. Un resultado incierto mantiene `CancellationRequested` y la retención. Después de 24 horas, el resultado incierto pasa a `CancellationReviewRequired`. Repetir la solicitud mientras está pendiente consulta a Transbank y devuelve el estado vigente.

Los demás estados son `AwaitingPayment`, `PendingVerification`, `Paid`, `NotCompleted`, `ReviewRequired`, `StockIncident` y `Refunded`. La API valida el resultado bancario, actualiza stock y carrito y encola un único comprobante para las ventas aprobadas. Los administradores pueden consultar incidencias y pedir una revisión. Una devolución iniciada en el portal del proveedor se registra cuando Webpay confirma la reversa o anulación completa.

Para habilitar el flujo en las VM, seguir el orden de respaldo, migración, permisos y validación. [Plan y despliegue de Webpay](PLAN_WEBPAY.md)

### Catálogo

El catálogo devuelve una lista de objetos con `id`, `sku`, `name`, `category`, `presentation`, `price`, `stock` e `imageUrl`. `id`, `price` y `stock` son números. `imageUrl` admite `null`.

Aplica la migración `CrearProductos` antes de usar esta ruta. En una base de demostración, ejecuta `deploy/catalogo-demo.sql` con un usuario que pueda insertar, leer y actualizar las referencias de imagen. Al repetir la carga se completan las imágenes faltantes de los SKU de ejemplo y se conservan sus datos y referencias existentes.

Angular sirve las fotos de prueba desde `frontend/public/demo/products`. El diseño previsto para productos reales mantiene las imágenes en el servidor de archivos y guarda su referencia en `image_url`. En la VM, el usuario de la API necesita permiso de lectura sobre `products`.

Respuesta de `/api/health`:

```json
{"status":"ok","service":"dumbo-api","version":"0.1.0"}
```

Respuesta de `/api/health/ready` con conexión:

```json
{"status":"ready","checks":{"database":"up"}}
```

Sin conexión devuelve 503, contenido `application/problem+json` y `code: DATABASE_UNAVAILABLE`. No expone contraseñas ni detalles internos. Un 200 no demuestra que haya tablas migradas o funcionalidades de negocio implementadas.

## Contratos de negocio por definir

| Flujo | Acuerdo necesario |
| --- | --- |
| Cuentas | Datos sin RUT; correo normalizado único; contraseña propia, activación, permisos y estados. |
| Productos | Identificador interno, SKU, presentación vendible, precio CLP, stock e imagen. |
| Carrito y compra | Propietario, cantidades enteras, stock, totales del servidor y estados de pago. |
| Listados y errores | Filtros, paginación, fechas, códigos HTTP y mensajes por campo. |

Para cada endpoint nuevo registrar **método/ruta, actor autorizado, solicitud, respuesta y errores**, con ejemplos. Frontend y backend pueden acordarlo antes de terminar la pantalla o las tablas.

No aceptar desde Angular un rol o propietario arbitrario, un total de compra definitivo ni credenciales de BD. Esta tabla identifica acuerdos pendientes y no acredita que los RF estén completos.
