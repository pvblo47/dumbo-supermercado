# Contrato de alta de productos

Describe **rutas, campos y respuestas** del alta manual y de la subida de imágenes.

- **Estado:** el alta manual y la subida de imágenes están implementadas y probadas.
- **Requisitos del ERS:** RF-004, NF01 y NF02.

## 1. Convenciones generales

| Tema | Acuerdo |
|---|---|
| Base | Todas las rutas cuelgan de `/api`. En desarrollo el front usa el proxy a la API; en las VM, nginx. |
| Formato | JSON con nombres en `camelCase`. La subida de imágenes usa `multipart/form-data`. |
| Sesión | Se envía el JWT de `POST /api/auth/login` en cada petición: `Authorization: Bearer <accessToken>`. |
| Acceso | Solo `Worker` y `Admin`. Un `Client` recibe **403**; sin token, **401**. |
| Revalidación | El backend consulta la cuenta en cada petición protegida (NF02). Si la cuenta se deshabilita, el mismo token pasa a dar **401**. |
| Errores | Formato `application/problem+json` con `title` (mensaje para mostrar), `status` y, cuando corresponde, `code` (texto fijo para que la vista decida) y `errors` (por campo). |
| Sin cuerpo | **401** y **403** devuelven solo el código HTTP, sin `code`. El front los maneja por el estado. |
| JSON mal formado | **400** con el formato por defecto del framework (sin `code`). No debería ocurrir desde el front. |

## 2. Resumen de rutas

| Ruta | Para qué | Respuestas |
|---|---|---|
| `GET /api/products/options` | Listas cerradas del formulario (categorías y unidades) | **200** |
| `POST /api/products/images` | Subir una o varias imágenes JPG o PNG | **200** · **400** `VALIDATION_ERROR` |
| `POST /api/products` | Crear un producto | **201** producto · **400** `VALIDATION_ERROR` · **409** `SKU_ALREADY_REGISTERED` |

`GET /api/products` (catálogo público) no cambia. No expone `stockMin`, descripción ni unidad de medida.

## 3. Opciones del formulario — `GET /api/products/options`

Entrega las listas cerradas del formulario. La categoría y la unidad de medida son listas desplegables: el front **no** las escribe a mano, las pide a la API.

```json
{
  "categories": ["Frutas y verduras", "Lácteos", "Panadería", "Despensa", "Bebidas", "Congelados", "Hogar y limpieza", "Carnes"],
  "units": ["Unidad", "Kilogramo", "Gramo", "Litro", "Mililitro", "Paquete"]
}
```

## 4. Subir imágenes — `POST /api/products/images`

La imagen **se sube aparte** y el producto solo guarda una referencia a ella. El mismo mecanismo servirá para la carga masiva.

**Solicitud:** `multipart/form-data`, campo **`files`** (uno o varios, máximo 10 por solicitud).

| Regla | Detalle |
|---|---|
| Formato | JPG, JPEG o PNG. El contenido debe ser realmente una imagen; no basta la extensión. |
| Tamaño | Máximo **2 MB** por archivo. |
| Nombre en el servidor | Se normaliza a minúsculas, sin tildes ni espacios: `Leche Entera.JPG` pasa a `leche-entera.jpg`. Ese nombre es la **referencia estable** del producto. |
| Duplicados | Si ya existe una imagen con ese nombre, se rechaza. Nunca se sobrescribe, para no cambiar sin querer la foto de otros productos. |

Respuesta **200**: cada archivo se procesa por separado, así que una imagen mala no impide subir las demás.

```json
{
  "uploaded": [
    { "fileName": "leche-entera.jpg", "imageUrl": "/api/media/products/leche-entera.jpg" }
  ],
  "rejected": [
    { "originalName": "foto.gif", "code": "INVALID_IMAGE_NAME", "reason": "El archivo debe tener extensión .jpg, .jpeg o .png" }
  ]
}
```

Códigos de `rejected`:

| `code` | Cuándo ocurre |
|---|---|
| `INVALID_IMAGE_NAME` | Extensión distinta de .jpg, .jpeg o .png, o nombre inutilizable |
| `EMPTY_IMAGE` | El archivo está vacío |
| `IMAGE_TOO_LARGE` | Supera los 2 MB |
| `INVALID_IMAGE_CONTENT` | El contenido no es un JPG ni un PNG real |
| `IMAGE_ALREADY_EXISTS` | Ya hay una imagen con ese nombre |

**400** (`VALIDATION_ERROR`) si no se adjunta ningún archivo o hay más de 10.

Para mostrar la imagen se usa `imageUrl` tal cual, sin anteponer nada: es una ruta relativa que pasa por el mismo proxy que `/api`.

```html
<img [src]="product.imageUrl">
```

## 5. Crear un producto — `POST /api/products`

| Campo | Tipo | Obligatorio | Regla |
|---|---|---|---|
| `sku` | texto | Sí | Letras sin tilde, números, `-`, `_` y `.`. Máx. 80. Se guarda en MAYÚSCULAS. Único, sin distinguir mayúsculas. |
| `name` | texto | Sí | Máx. 200. |
| `description` | texto | No | Máx. 2000. |
| `category` | texto | Sí | Una de `categories`. Acepta mayúsculas o tildes distintas. |
| `presentation` | texto | No | Máx. 100. Si no se envía, se usa la unidad de medida. |
| `unitOfMeasure` | texto | Sí | Una de `units`. |
| `price` | número | Sí | Pesos chilenos **enteros**, mayor a 0, máx. 99.999.999. |
| `stock` | entero | Sí | Entero ≥ 0 (stock inicial). |
| `stockMin` | entero | Sí | Entero ≥ 0 (stock crítico para alertas). |
| `imageUrl` | texto | No | Debe ser **exactamente** el `imageUrl` que devolvió la subida (sección 4). No se aceptan enlaces externos. |

Los números van como **número JSON** (`"price": 1190`), no como texto (`"1190"`).

Solicitud de ejemplo:

```json
{
  "sku": "LECHE-ENT-1L",
  "name": "Leche entera 1 L",
  "description": "Leche entera UHT",
  "category": "Lácteos",
  "presentation": "1 litro",
  "unitOfMeasure": "Litro",
  "price": 1190,
  "stock": 24,
  "stockMin": 6,
  "imageUrl": "/api/media/products/leche-entera.jpg"
}
```

### Respuesta · 201

Devuelve el producto guardado, con los valores ya normalizados (por ejemplo, el SKU en mayúsculas y la categoría con su nombre oficial).

```json
{
  "id": 41,
  "sku": "LECHE-ENT-1L",
  "name": "Leche entera 1 L",
  "description": "Leche entera UHT",
  "category": "Lácteos",
  "presentation": "1 litro",
  "unitOfMeasure": "Litro",
  "price": 1190,
  "stock": 24,
  "stockMin": 6,
  "imageUrl": "/api/media/products/leche-entera.jpg"
}
```

### Errores

| Estado | `code` | Cuándo ocurre y qué hace Angular |
|---|---|---|
| **400** | `VALIDATION_ERROR` | Hay datos que corregir. La API informa **todos** los campos con error a la vez. Mostrar cada mensaje junto a su campo. |
| **400** | — | Un número llegó como texto o con formato inválido. Es el error estándar de ASP.NET, sin `code`. No debería ocurrir si el front envía números. |
| **401** | — | Sesión ausente, vencida o cuenta que dejó de estar activa. Volver a `/login`. |
| **403** | — | Sesión válida pero con rol `Client`. |
| **409** | `SKU_ALREADY_REGISTERED` | El SKU ya existe. Marcar el campo SKU con el mensaje. |

En `VALIDATION_ERROR` la clave de `errors` es el nombre del campo de la solicitud. Si el `imageUrl` no corresponde a una imagen subida, el error llega en `errors.imageUrl`.

```json
{
  "title": "Hay datos que corregir",
  "status": 400,
  "code": "VALIDATION_ERROR",
  "errors": {
    "price": ["El precio debe ser mayor a 0"],
    "stock": ["El stock inicial debe ser un entero mayor o igual a 0"]
  }
}
```

Conflicto de SKU (409). El mensaje es el literal del ERS:

```json
{
  "title": "El SKU ya se encuentra registrado",
  "status": 409,
  "code": "SKU_ALREADY_REGISTERED",
  "errors": { "sku": ["El SKU ya se encuentra registrado"] }
}
```

## 6. Frontend · Formulario de alta

| Pantalla o acción | Comportamiento a implementar |
|---|---|
| **Campos** | Un campo por cada fila de la tabla de la sección 5. Categoría y unidad son listas desplegables alimentadas por `GET /api/products/options`. |
| **Imagen** | Al elegir el archivo, subirlo con `POST /api/products/images` y guardar el `imageUrl` devuelto. Mostrar una vista previa con ese `imageUrl`. Si llega algo en `rejected`, mostrar su `reason`. |
| **Confirmación (NF01)** | Antes de enviar, mostrar el modal «¿Está seguro que desea incorporar 1 producto al catálogo?». La API no lo pide; es responsabilidad del front. |
| **Envío** | Al confirmar, `POST /api/products` con el `imageUrl` guardado. Deshabilitar el botón mientras se espera la respuesta. |
| **Errores** | Mostrar cada mensaje de `errors` junto a su campo. Si llega `SKU_ALREADY_REGISTERED`, marcar el campo SKU. |
| **Abandono** | Si la persona deja el formulario después de subir la imagen, esta queda subida y puede reutilizarse. No hay que borrarla. |
| **Éxito** | Con el **201**, volver al listado o limpiar el formulario y avisar que el producto se incorporó al catálogo. |

## Backend · Datos e invariantes

- Antes de publicar esta versión de la API, aplicar la migración `AgregarDescripcionYUnidadProducto` (columnas `description` y `unit_of_measure`). Los productos anteriores quedan con unidad `Unidad` y sin descripción.
- El SKU es único sin distinguir mayúsculas. Se comprueba antes de guardar y, además, la restricción única de la base cubre dos altas simultáneas: la perdedora recibe el mismo **409**.
- Las imágenes se guardan en disco en `ProductImages:Path` (en Docker, `/data/product-images`, que debe ser un volumen para que sobreviva a las actualizaciones). Se sirven con `X-Content-Type-Options: nosniff`.
- El usuario de la API necesita `SELECT` e `INSERT` sobre `products` (y su secuencia).
- El precio es entero en pesos, aunque la columna sea `numeric(12,2)`. La API rechaza decimales.

## Pruebas de aceptación

| Caso | Resultado esperado |
|---|---|
| Trabajador crea un producto válido | **201** con el producto normalizado. Aparece en `GET /api/products`. |
| SKU repetido, incluso con otras mayúsculas (`leche-ent-1l`) | **409** `SKU_ALREADY_REGISTERED`. No se crea nada. |
| Precio 0, stock negativo y categoría inexistente a la vez | **400** con los tres errores en `errors`. |
| Precio enviado como texto (`"1190"`) | **400** estándar, sin `code`. |
| Subir `Leche Entera.JPG` válido | **200**, `fileName` `leche-entera.jpg`. La URL se abre en el navegador y muestra la imagen. |
| Subir el mismo nombre otra vez | `rejected` con `IMAGE_ALREADY_EXISTS`. La imagen original no cambia. |
| Subir un `.gif`, o un `.png` que no es imagen | `rejected` con `INVALID_IMAGE_NAME` o `INVALID_IMAGE_CONTENT`. |
| Crear un producto con un `imageUrl` externo o no subido | **400** con el error en `errors.imageUrl`. |
| Cliente o sesión ausente | **403** o **401**. Nada se crea. |

## 7. Pendiente (aún no existe)

- **Carga masiva por CSV y Excel**, con plantilla descargable, validación de todo el archivo (SKU repetido, errores por fila con su número) y guardado del lote completo solo si no hay ningún error. Se documentará en este mismo archivo cuando se implemente.
- Edición y baja de productos.

## Referencias de trabajo

- [ERS · RF-004](ERS.md#rf-004), [NF01](ERS.md#req-nf01-requerimientos-de-interfaz) y [NF02](ERS.md#req-nf02-requerimientos-de-seguridad).
- [Decisiones y pendientes](DECISIONES_Y_PENDIENTES.md): el lote atómico de la carga masiva y la lista fija de categorías son acuerdos del equipo.
- [Contratos de API](CONTRATOS_API.md) y [contrato del carrito](CONTRATO_CARRITO.md), que usan el mismo formato de errores.
