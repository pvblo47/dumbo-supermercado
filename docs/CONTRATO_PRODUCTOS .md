# Contrato de alta de productos · RF-004

Describe **rutas, campos y respuestas** del alta manual, la subida de imágenes y la carga masiva por CSV o Excel.

- **Estado:** el alta manual, la subida de imágenes y la carga masiva (plantilla, validación y confirmación) están implementadas y probadas.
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
| `GET /api/products/import/template` | Descargar la plantilla oficial (`?format=xlsx` o `csv`) | **200** archivo · **400** `INVALID_IMPORT_FORMAT` |
| `POST /api/products/import/validate` | Validar un archivo completo sin guardar nada | **200** informe · **400** `INVALID_IMPORT_FILE` · **413** `IMPORT_FILE_TOO_LARGE` |
| `POST /api/products/import` | Guardar el lote completo (solo si no hay errores) | **201** `{ imported }` · **422** informe de errores · **400** · **413** |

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

## 7. Carga masiva (CSV y Excel)

**Regla: todo o nada.** Si una sola fila tiene error, **no se guarda nada**. La API informa **todos** los errores a la vez, con número de fila y motivo, para corregir el archivo y volver a subirlo.

El flujo tiene **dos pasos** y el archivo se envía en ambos (el front lo mantiene en memoria entre uno y otro):

1. **Validar** (`POST /api/products/import/validate`). No guarda nada. Si hay errores, se muestra el informe y **no se pide confirmación**. Si está todo correcto, se muestra el modal NF01: «¿Está seguro que desea incorporar N productos al catálogo?».
2. **Confirmar** (`POST /api/products/import`), con el mismo archivo. La API **vuelve a validar todo** antes de guardar, porque otra persona pudo crear un SKU entre un paso y otro, y guarda el lote completo en una sola transacción.

### 7.1 Plantilla — `GET /api/products/import/template`

`?format=xlsx` (por defecto) o `?format=csv`. Devuelve el archivo para descargar (`plantilla-productos.xlsx` o `plantilla-productos.csv`). Un formato distinto responde **400** `INVALID_IMPORT_FORMAT`. Se descarga con el token, así que el front usa `HttpClient` con `responseType: 'blob'` y no un enlace directo.

El Excel trae dos hojas: **Productos** (solo los encabezados) e **Instrucciones** (la regla de cada columna). El CSV usa `;` como separador.

| Columna | Obligatoria | Regla |
|---|---|---|
| `SKU` | Sí | Igual que en el alta manual. Único en el archivo y en el catálogo. |
| `Nombre` | Sí | Máx. 200. |
| `Descripcion` | No | Máx. 2000. |
| `Categoria` | Sí | Una de las categorías de `GET /api/products/options`. |
| `Presentacion` | No | Máx. 100. Si se omite, se usa la unidad de medida. |
| `UnidadMedida` | Sí | Una de las unidades de `GET /api/products/options`. |
| `Precio` | Sí | Pesos enteros, mayor a 0, **sin separador de miles ni decimales**. |
| `StockInicial` | Sí | Entero ≥ 0. |
| `StockMinimo` | Sí | Entero ≥ 0. |
| `Imagen` | No | **Nombre** de una imagen ya subida (sección 4), por ejemplo `leche-entera.jpg`. |

Reglas del archivo:

- Los encabezados deben ser **exactamente** los de la plantilla y en ese orden (no importan mayúsculas ni tildes).
- Máximo **5 MB** y **2000 productos** por archivo.
- Formatos: `.xlsx` (se lee la primera hoja) y `.csv` (separador `;` o `,`, UTF-8 o ANSI).
- Las filas completamente vacías se ignoran.
- **Imagen:** no se incrustan fotos ni se aceptan enlaces externos. La columna lleva el nombre de una imagen que ya se subió con `POST /api/products/images`. Si no existe, esa fila tiene error.
- **Número de fila:** es el que ve la persona en Excel. La fila 1 es el encabezado y el primer producto está en la fila 2.

### 7.2 Validar — `POST /api/products/import/validate`

**Solicitud:** `multipart/form-data`, campo **`file`** (un archivo `.xlsx` o `.csv`).

Respuesta **200** con el archivo correcto:

```json
{
  "valid": true,
  "totalRows": 120,
  "productCount": 120,
  "totalErrors": 0,
  "errors": []
}
```

Respuesta **200** con errores (`valid: false`):

```json
{
  "valid": false,
  "totalRows": 4,
  "productCount": 0,
  "totalErrors": 3,
  "errors": [
    { "row": 3, "column": "Precio", "reason": "Precio no numérico", "message": "Fila 3: Precio no numérico" },
    { "row": 4, "column": "SKU", "reason": "El SKU ya se encuentra registrado", "message": "Fila 4: El SKU ya se encuentra registrado" },
    { "row": 5, "column": "SKU", "reason": "El SKU está repetido en el archivo (ya aparece en la fila 2)", "message": "Fila 5: El SKU está repetido en el archivo (ya aparece en la fila 2)" }
  ]
}
```

- `message` es el texto listo para mostrar, con el formato del ERS: «Fila 14: Precio no numérico».
- `column` es el nombre de la columna de la plantilla, o `null` si el error afecta a toda la fila.
- La lista trae como máximo **200** errores, ordenados por fila. `totalErrors` es el total real: si es mayor a 200, mostrar «y N errores más».
- Un SKU que ya existe en el catálogo usa el mismo mensaje del alta manual: «El SKU ya se encuentra registrado».
- Los textos de `reason` son los de la API; el front los muestra tal cual, sin armarlos.

Errores del **archivo** (no de las filas). No hay informe, solo `code` y `title`:

| Estado | `code` | Cuándo ocurre |
|---|---|---|
| **400** | `INVALID_IMPORT_FILE` | Archivo vacío, extensión distinta de `.xlsx`/`.csv`, encabezados que no coinciden con la plantilla, Excel dañado, CSV con comillas sin cerrar, solo encabezado o más de 2000 productos. El `title` explica el motivo. |
| **413** | `IMPORT_FILE_TOO_LARGE` | Supera los 5 MB. |
| **401** / **403** | — | Sin sesión, o rol `Client`. |

### 7.3 Confirmar — `POST /api/products/import`

Misma solicitud que la validación (`multipart/form-data`, campo **`file`**).

| Estado | Cuándo ocurre | Qué hace Angular |
|---|---|---|
| **201** | Se guardó el lote completo. | Mostrar «Se incorporaron N productos al catálogo» y volver al listado. |
| **422** | El archivo tiene errores. **No se guardó nada.** | Mostrar el informe y pedir corregir y volver a subir. |
| **400** / **413** | Problema del archivo (igual que en 7.2). | Mostrar el `title`. |

Respuesta **201**:

```json
{ "imported": 120 }
```

Respuesta **422**: mismo cuerpo que el informe de errores de 7.2 (`valid: false`, `totalRows`, `productCount: 0`, `totalErrors` y `errors`). Puede aparecer aunque la validación previa haya salido bien, si otra persona creó un SKU o borró una imagen entre un paso y otro.

Si hay un corte de red o un timeout al confirmar, no reenviar automáticamente. Volver a validar el archivo: si los SKU ya existen, la validación lo informará y se evita duplicar el lote.

## 8. Pendiente (aún no existe)

- Edición y baja de productos.

## Backend · Datos e invariantes

- Antes de publicar esta versión de la API, aplicar la migración `AgregarDescripcionYUnidadProducto` (columnas `description` y `unit_of_measure`). Los productos anteriores quedan con unidad `Unidad` y sin descripción.
- El SKU es único sin distinguir mayúsculas. Se comprueba antes de guardar y, además, la restricción única de la base cubre dos altas simultáneas: la perdedora recibe el mismo **409**.
- Las imágenes se guardan en disco en `ProductImages:Path` (en Docker, `/data/product-images`, que debe ser un volumen para que sobreviva a las actualizaciones). Se sirven con `X-Content-Type-Options: nosniff`.
- El usuario de la API necesita `SELECT` e `INSERT` sobre `products` (y su secuencia).
- El precio es entero en pesos, aunque la columna sea `numeric(12,2)`. La API rechaza decimales.
- La carga masiva valida primero todo el archivo y guarda el lote con **un solo guardado** de EF Core, que PostgreSQL ejecuta como una única transacción: o entran todas las filas o ninguna. Si dos cargas chocan por un SKU, la restricción única revierte el lote y la API responde **422** con el detalle por fila.
- El archivo no se guarda en el servidor: se lee en memoria y se descarta.
- La API necesita `INSERT` sobre `products`, y solo `SELECT` para validar los SKU existentes.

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
| Descargar la plantilla `.xlsx` y `.csv` | Ambas se abren en Excel con los 10 encabezados. Subir la plantilla vacía da **400** (no tiene productos). |
| Archivo con 3 filas correctas | Validar da `valid: true`, `productCount: 3`. Confirmar da **201** `{ "imported": 3 }` y los 3 productos aparecen en el catálogo. |
| Archivo con una fila mala entre 120 | Validar y confirmar dan el informe con la fila y el motivo. **No se guarda ninguna fila**, ni las 119 buenas. |
| SKU repetido dentro del archivo | El error aparece en la fila posterior, con la fila donde apareció primero. |
| SKU que ya existe en el catálogo | Mismo mensaje que el alta manual, con su número de fila. |
| Columna `Imagen` con un nombre que no se subió | Error en esa fila. Subir la imagen y volver a validar lo corrige. |
| Encabezados distintos a la plantilla | **400** `INVALID_IMPORT_FILE`. |
| Archivo de más de 5 MB | **413** `IMPORT_FILE_TOO_LARGE`. |

## Referencias de trabajo

- [ERS · RF-004](ERS.md#rf-004), [NF01](ERS.md#req-nf01-requerimientos-de-interfaz) y [NF02](ERS.md#req-nf02-requerimientos-de-seguridad).
- [Decisiones y pendientes](DECISIONES_Y_PENDIENTES.md): el lote atómico de la carga masiva y la lista fija de categorías son acuerdos del equipo.
- [Contratos de API](CONTRATOS_API.md) y [contrato del carrito](CONTRATO_CARRITO.md), que usan el mismo formato de errores.
