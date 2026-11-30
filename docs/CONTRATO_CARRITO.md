# Contrato de carrito · RF-005

**Primera entrega de backend.** Esta implementación cubre `GET /api/cart` y `POST /api/cart/items`. El contrato mantiene las respuestas que usará frontend. La edición y eliminación de líneas quedan para el siguiente tramo.

## Alcance y compatibilidad

RF-005 exige un carrito personal, cantidades enteras positivas, acumulación del mismo producto, validación de stock y el estado **Agotado**. NF02 exige comprobar el dueño y los permisos en la API. La edición y eliminación de líneas permiten implementar el selector y el botón **Quitar** del mockup. La compra queda para RF-006. Agregar al carrito no reserva ni descuenta inventario.

- **Catálogo.** Se mantiene `GET /api/products` y su modelo Angular `Product`. `productId` en el carrito equivale a `Product.id` (entero), aunque el SKU se siga usando para mostrar el código. La ficha actual `/catalogo/producto/:id` obtiene el producto desde ese listado. El carrito no depende de incorporar una API de detalle.
- **Sesión.** Se reutiliza el `accessToken` de `POST /api/auth/login` y, cuando se necesite el perfil, `GET /api/auth/me`. No cambia el login que está integrando Alonso. `/api/clients` es para gestión por personal y no interviene en este flujo.
- **Ficha e imágenes.** Se reutilizan nombre, presentación, imagen opcional, precio y stock. La descripción exigida por RF-005 sigue pendiente si el catálogo aún no la expone. Este contrato no da por cerrado ese punto ni cambia la carga de imágenes de RF-004.
- **Unidades.** Una cantidad de 2 representa dos presentaciones vendibles. Por ejemplo, dos bolsas de 1 kg. Las fracciones siguen fuera del alcance de RF-005 y la interpretación se registra como propuesta P-05.

## API del carrito

Todas las rutas requieren `Authorization: Bearer <accessToken>` y una cuenta activa con rol `Client`. El backend toma el identificador GUID del claim `sub` y valida la sesión y el rol igual que las rutas protegidas existentes. No se acepta un identificador de dueño desde Angular. Respuestas de carrito privadas con `Cache-Control: no-store`.

| Método y ruta | Solicitud JSON | Respuesta y efecto |
|---|---|---|
| `GET /api/cart` | Sin cuerpo | **200** con el carrito actual del cliente. Si aún no agregó productos, entrega el carrito vacío sin crear filas. |
| `POST /api/cart/items` | `{"productId":4,"quantity":2}` | **200** con el carrito actualizado. Agrega 2 unidades. Si ya había una, quedan 3 siempre que alcance el stock. |
| `PUT /api/cart/items/{productId}` *(siguiente tramo)* | `{"quantity":1}` | **200** con el carrito actualizado. Reemplaza la cantidad de la línea existente por 1. Si la línea no existe, devuelve 404. |
| `DELETE /api/cart/items/{productId}` *(siguiente tramo)* | Sin cuerpo | **200** con el carrito actualizado. Quita la línea de ese cliente. Si ya estaba ausente, devuelve el carrito actual. |

`productId` y `quantity` son enteros positivos de 32 bits. Rechazar campos requeridos ausentes, nulos, cadenas, valores negativos, cero, fracciones o valores fuera de rango. El cero no elimina una línea. Para quitarla se usa DELETE. No se envían precios, stock, subtotales, total ni roles en la solicitud.

### Respuesta común · 200

Ejemplo con dos unidades del Pan integral de los datos de demo:

```json
{
  "items": [
    {
      "productId": 4,
      "sku": "DEMO-PAN",
      "name": "Pan integral",
      "presentation": "500 g",
      "imageUrl": null,
      "unitPrice": 2490,
      "availableStock": 12,
      "quantity": 2,
      "lineTotal": 4980
    }
  ],
  "itemCount": 2,
  "total": 4980,
  "currency": "CLP"
}
```

- `itemCount` suma unidades, no líneas. Alimenta la insignia del encabezado y el resumen. Para contar productos distintos, Angular usa `items.length`.
- `unitPrice` y `availableStock` se leen del catálogo al armar la respuesta. `lineTotal = unitPrice × quantity` y `total` es la suma de líneas. La API calcula con decimales, de acuerdo con el tipo de precio actual (`numeric(12,2)`). Angular muestra los importes de la respuesta. Puede reutilizar el formato CLP existente para pesos enteros. Si hay fracciones, debe mostrarlas explícitamente mientras se acuerda la regla de montos de RF-006. El contrato del carrito no redondea valores para pagar.
- Vacío: `{"items":[],"itemCount":0,"total":0,"currency":"CLP"}`.
- Si el stock baja después de agregar, GET conserva la cantidad guardada y entrega el stock actual. Angular marca la línea insuficiente si `quantity > availableStock` y permite quitarla o ajustarla a una cantidad válida. Ver el carrito nunca recorta ni elimina líneas automáticamente.
- Los importes son estimados al momento de la respuesta. Si el precio cambia, el próximo GET devuelve el nuevo precio y total sin alterar la cantidad guardada.

### Errores

Para errores de negocio, seguir el patrón de cuentas con `application/problem+json`, `status`, `title` y `code`. Para validación por campo, usar también `errors`, con claves `productId` o `quantity` cuando se conozca el campo. Frontend debe tolerar errores generados por el framework sin `code` y respuestas de autenticación sin un cuerpo JSON.

| Estado | Código de negocio | Cuándo ocurre y qué hace Angular |
|---|---|---|
| **400** | `VALIDATION_ERROR` | Solicitud o cantidad inválida. Mostrar el error junto al campo cuando esté disponible. |
| **401** | — | Sesión ausente, expirada, inválida o cuenta que dejó de estar activa. Limpiar el estado de carrito en la UI y ofrecer iniciar sesión. |
| **403** | — | Sesión válida con rol distinto de `Client`. Ocultar el carrito y mostrar que la operación requiere una cuenta de cliente. |
| **404** | `PRODUCT_NOT_FOUND` | El producto no existe al intentar agregarlo. Actualizar el catálogo. |
| **404** | `CART_ITEM_NOT_FOUND` | Se intenta editar una línea que ya no existe en el carrito propio. Recargar el carrito. |
| **409** | `INSUFFICIENT_STOCK` | La cantidad resultante supera el stock actual, incluso con stock cero. Mantener la cantidad anterior, mostrar el mensaje del ERS y refrescar el estado. |

Ejemplo de conflicto al intentar acumular 13 unidades con 12 disponibles:

```json
{
  "status": 409,
  "title": "La cantidad seleccionada supera el stock disponible",
  "code": "INSUFFICIENT_STOCK",
  "productId": 4,
  "availableStock": 12
}
```

Si hay un timeout de escritura, recuperar el estado con GET antes de ofrecer un nuevo intento. POST suma unidades cada vez que se aplica. Reenviarlo automáticamente puede duplicar la cantidad. No mostrar éxito hasta tener una respuesta exitosa o confirmar el estado mediante una nueva lectura.

## Backend · Datos e invariantes

- Una línea persistente por `(clientId, productId)`, con referencias al usuario y al producto, restricción única y cantidad positiva. Para RF-005 basta una tabla de líneas del carrito. El precio permanece en catálogo y se fijará en el pedido cuando se implemente RF-006.
- Sumar en POST y validar la cantidad acumulada antes de guardar. En PUT, validar la cantidad final. Leer la cantidad, comprobar el stock vigente y guardar como una operación atómica. Serializar escrituras concurrentes por cliente, o usar una estrategia equivalente con restricción única y reintento controlado de conflictos de BD. Dos agregados simultáneos no pueden perder unidades ni dejar una cantidad fuera del stock validado.
- Si hay error, el carrito persistido queda igual. Dos clientes pueden agregar el mismo producto porque un carrito no bloquea inventario para el resto. La compra hará la validación y reserva atómicas de RF-006/D05.
- Antes de publicar esta versión de la API, aplicar `CrearCarrito` después de `AgregarVersionSesion`. El usuario de la API necesita `SELECT, INSERT, UPDATE, DELETE` sobre `cart_items`. La consulta de stock usa el permiso de lectura de `products`.
- La baja lógica de un cliente descarta su carrito en la misma transacción, como indica D07.3. La restauración no recupera las líneas descartadas.

## Frontend · Recorrido basado en el mockup

| Pantalla o acción | Comportamiento a implementar |
|---|---|
| **Catálogo, vista rápida y ficha** | Conservar el catálogo, sus filtros y la ficha de Alonso. Reutilizar un selector de enteros para **Agregar**. Si el stock visible es cero, mostrar **Agotado** deshabilitado. El límite mostrado puede descontar las unidades ya agregadas, pero la API confirma el stock definitivo. |
| **Agregar y aviso** | Con sesión de cliente, enviar el POST y actualizar la insignia y el total con la respuesta. Mostrar **Agregado a tu carrito**, con **Ver carrito** y **Seguir comprando**. Preservar los filtros durante la acción. Si no hay sesión, ofrecer inicio de sesión y regreso al producto, sin crear un carrito persistente de invitado ni repetir el agregado automáticamente. Es una decisión propuesta para esta primera versión. |
| **Carrito** | Proponer `/carrito` para las líneas, imagen o sustituto, precio unitario, selector, subtotal y **Quitar**. Mostrar el resumen y total CLP como en el mockup. Deshabilitar el control durante su operación y conservar la cantidad anterior si falla. Incluir carga, vacío, error con reintento y línea sin stock. |
| **Sesión** | Usar el servicio de sesión de Alonso para adjuntar el JWT a la propia API. Recargar el carrito al iniciar sesión o recuperar la sesión. Al salir o cambiar de cuenta, descartar los datos de la cuenta anterior en memoria. PostgreSQL conserva el carrito del cliente al cerrar sesión. |
| **Navegación y UX** | Usar rutas relativas a `environment.apiBaseUrl` para pasar por el proxy de Angular o Nginx. Mantener el aviso accesible y permitir cerrarlo. Los botones de cantidad y quitar son acciones directas. Las confirmaciones se concentran en la compra, como en el recorrido del mockup. Las sugerencias y el carrusel pueden incorporarse después sin cambiar el contrato de carrito. |

## Continuación hacia compra · RF-006

El mockup organiza la compra en **Carrito → Datos y pago → Confirmación**. Mantener ese recorrido y el resumen de líneas, cantidades y total. **Datos y pago** puede reutilizar el perfil autenticado. «Retiro en tienda» sigue como propuesta del prototipo. La sucursal, el horario y la modalidad definitiva se acuerdan antes de convertirlos en campos obligatorios.

1. **Carrito.** El CTA puede llamarse **Revisar y pagar** cuando exista el paso siguiente. Durante RF-005 mostrar **Ver carrito** en el aviso y señalar que el pago está pendiente de integración. El pago simulado del mockup sigue como referencia visual.
2. **Datos y pago.** La futura API vuelve a calcular importes y disponibilidad. La interfaz permite revisar los datos y después confirmar el monto de la compra conforme a NF01/RF-006. Si cambia el monto o falta stock, volver a la revisión antes de enviar a pagar. El total enviado por Angular, si se usa para detectar cambios, nunca autoriza por sí solo un cobro.
3. **Webpay Plus.** Tras la confirmación, el backend registra el pedido, valida la cuenta y reserva stock según D05 antes de crear la transacción. Dumbo envía al usuario al formulario alojado por Transbank. El ejemplo oficial hace POST al URL de Webpay con `token_ws`. El frontend de Dumbo no captura datos de tarjetas. El retorno del navegador solo inicia la verificación. El backend comprueba `response_code = 0`, estado `AUTHORIZED`, monto y orden antes de declarar la compra pagada. [Creación y formulario Webpay Plus](https://proyecto-ejemplo-net.transbankdevelopers.cl/webpay-plus/create) · [Referencia oficial Webpay Plus](https://proyecto-ejemplo-php.transbankdevelopers.cl/api-reference/webpay-plus)
4. **Confirmación.** Mostrar el estado que devuelve la API: pagado, no completado o pendiente de verificación. Si el pago se aprueba, aplicar los efectos una sola vez y actualizar el carrito. Si se rechaza, se aborta o caduca de forma confirmada, conservarlo. Si el resultado es incierto, seguir D05. Al implementar RF-006 hay que acordar qué ocurre si se intenta editar el carrito con un pago activo, para que la confirmación de un pedido no borre cambios posteriores.

Este puente describe la integración esperada y sus límites. Las rutas de checkout y el contrato del retorno, idempotencia, montos en pesos y conciliación se especificarán en el contrato de RF-006.

## Pruebas de aceptación

| Caso | Resultado esperado |
|---|---|
| Cliente con carrito nuevo | GET 200 con lista vacía, contador 0 y total 0. |
| Agregar 2 unidades de un producto a $2.490 y agregar 1 más | Una línea de 3 unidades, total $7.470. Recargar la web mantiene la línea. |
| Cambiar la misma línea a 1 y quitarla | PUT devuelve total $2.490. DELETE devuelve el carrito vacío. Repetir DELETE conserva ese resultado. |
| Cantidad inválida o producto inexistente | 400 o 404 según el caso. Ninguna línea cambia. |
| Acumulado 13 con stock 12 | 409 con el mensaje del ERS. Se conserva la cantidad anterior y el stock físico permanece igual. |
| Stock cero o caída de stock con línea existente | La ficha muestra **Agotado**. El carrito conserva la línea, advierte el problema y permite quitarla. |
| Dos agregados concurrentes hacen que el acumulado supere stock | Backend acepta solo los que caben. Queda una línea con un acumulado válido. |
| Dos clientes y una cuenta de personal | Cada cliente ve solo sus líneas. La cuenta de personal recibe 403. Sin sesión, 401. |
| Cambio de precio tras agregar | Al recargar el carrito la API devuelve el nuevo precio y un total recalculado. |
| Del catálogo filtrado a la ficha y al carrito | Agregar actualiza insignia y total. Seguir comprando mantiene la búsqueda o filtros de origen. |

## Referencias de trabajo

- [ERS · RF-005](ERS.md#rf-005), [RF-006](ERS.md#rf-006), [NF02](ERS.md#req-nf02-requerimientos-de-seguridad) y las decisiones D05 y D07 del ERS.
- [Decisiones y pendientes](DECISIONES_Y_PENDIENTES.md), en especial P-01 y P-05. D05 y D07 figuran como propuestas en esa revisión.
- [Contrato de productos y patrón de API](CONTRATOS_API.md), [PR #19 de Alonso](https://github.com/pvblo47/dumbo-supermercado/pull/19) y [corte de dev revisado](https://github.com/pvblo47/dumbo-supermercado/tree/ac09221512ef67634e745518da917e8fb782d97c).
- [Mockup del equipo en el commit revisado](https://github.com/pvblo47/mockup-dumbo/tree/c173f4f4f2bf495de43278c04370c28b5ce7934e). Se revisaron `dist/fusion.js`, `dist/storefront.js` y las capturas de carrito y pago simulado del Hito 1.
