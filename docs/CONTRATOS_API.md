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
| `DELETE /api/cart/items/{productId}` | 200 o 400 | Quita la línea, repetirlo no da error. |
| `GET /api/checkout/review` | 200, 401 o 403 | Revisa el carrito propio con el precio y el stock actuales para mostrar la confirmación de compra. |

Las rutas de carrito requieren una sesión de cliente. Los cuerpos, totales y errores están en el [contrato del carrito](CONTRATO_CARRITO.md).

### Revisión previa de compra · RF-006

`GET /api/checkout/review` requiere una sesión de cliente y se llama sin cuerpo. Devuelve 200 con `cart` (la misma estructura de `GET /api/cart`), `canProceed` e `issue`. Si el carrito tiene productos y el stock es suficiente, `canProceed` es `true` e `issue` es `null`. La pantalla usa `cart.total` y `cart.currency` para presentar el monto vigente.

Si el carrito está vacío o algún producto perdió stock, `canProceed` es `false` y `issue` contiene `code` (`CART_EMPTY` o `INSUFFICIENT_STOCK`) y `message`. Cada línea conserva la cantidad del cliente y muestra el stock disponible en `availableStock`. Requiere autenticación (401 sin sesión, 403 con rol de personal).

La revisión es de solo lectura. El futuro inicio de pago debe recalcular el monto y volver a validar y reservar las unidades antes de comunicarse con Webpay.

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
