# RF-008 · Contrato de lectura propuesto

Las tablas y el worker se describen en [deploy/reportes](../deploy/reportes/README.md). Alonso puede integrar las respuestas siguientes en el panel.

## Panel de administración

GET con JWT de Administrador. El prefijo es `/api/admin/reports`. Las ventas aceptan `from` y `to` en formato AAAA-MM-DD, ambos inclusive, y `category` con el nombre exacto. Sin fechas se consulta todo el histórico publicado. El stock admite solo categoría y refleja el último corte completo.

Ejemplo de `/summary?from=2026-12-01&to=2026-12-12` con datos ilustrativos en CLP

```json
{"corte":"2026-12-13T06:00:00+00:00","filasInvalidasDelCorte":0,"sinDatos":false,"mensaje":null,"datos":{
  "ventas":10000,"pedidos":2,"ticketPromedio":5000,"unidadesPromedio":2.5,
  "pedidosPorDia":[{"dia":"2026-12-12","pedidos":2}]
}}
```

`/summary` agrega `exclusiones`, también cuando `sinDatos` es verdadero:

```json
{"exclusiones":{"pedidos":3,"importe":1500,"motivos":[{"motivo":"TOTAL_DESCUADRADO","pedidos":2},{"motivo":"PRECIO_CERO","pedidos":1}],"pedidosSinFecha":1,"importeSinFecha":700}}
```

Son los pedidos pagados que el worker excluyó en las fechas consultadas, contados una vez por su motivo principal. No se filtran por categoría, porque se excluye el pedido completo. Los pedidos sin fecha de pago no pertenecen a un período y se informan siempre. Sin filtro de categoría, ventas más `importe` equivale al total pagado del origen para el mismo período.

Las otras rutas conservan el mismo envoltorio. Ejemplos del campo `datos`:

| Ruta | Ejemplo |
|---|---|
| `/products` | `[{"productoId":4,"nombre":"Pan integral","unidades":5}]` |
| `/categories` | `[{"categoria":"Panadería","unidades":5}]` |
| `/stock-by-category` | `[{"categoria":"Panadería","unidad":"Unidad","stock":12}]` |

Los rankings se ordenan por unidades descendentes. Categorías devuelve hasta cinco. Al filtrar categoría se cuentan los pedidos distintos que contienen esa categoría y se suman únicamente sus líneas. El ticket mide ingresos por pedido. La utilidad requiere costos históricos.

Sin resultados, las cuatro rutas devuelven HTTP 200 con este formato. El corte es nulo si todavía no se publicó ninguno.

```json
{"corte":null,"filasInvalidasDelCorte":0,"sinDatos":true,"mensaje":"Sin datos para el período seleccionado","datos":null}
```

HTTP 400 indica filtros inválidos, 401 sesión ausente o vencida, 403 rol insuficiente y 503 conexión de reportes ausente o consulta fallida. Mostrar el error de servicio por separado del estado vacío.

## Interfaz para el worker

La API valida el pedido completo antes de aplicar fechas o categoría. Si alguna línea carece de pedido, día, identificador de producto positivo, nombre o categoría, tiene unidades ausentes o no positivas, o un importe ausente, negativo o no finito, se descarta el pedido completo. También se descarta si sus líneas indican días de pago distintos. Esta regla se aplica al resumen y a ambos rankings. En inventario se valida cada fila por separado y se requiere categoría, unidad y stock no negativo. El cero es válido para stock.

`filasInvalidasDelCorte` cuenta filas descartadas por la API antes de los filtros. Si una de tres líneas es inválida, el contador suma tres. El contador no incluye las exclusiones previas del worker, que van en `exclusiones`, ni acredita que las ventas estén conciliadas.

El worker recalcula las ventas de pedidos en estado `Paid` con las cantidades y precios históricos, también para cuentas eliminadas. Si una línea es inválida, excluye el pedido completo. Publica ventas, stock y corte en una misma transacción. La vista de ventas puede asociar el histórico recalculado al corte vigente sin duplicarlo por cada ejecución.

## Prueba aislada

Con `DUMBO_TEST_DATABASE` apuntando exclusivamente a PostgreSQL de pruebas, ejecutar `dotnet test backend/Dumbo.sln --filter FullyQualifiedName~ReportEndpointTests`. El usuario de pruebas requiere CREATEDB para crear y retirar una base auxiliar con datos simulados. La cuenta de lectura de la aplicación no requiere ese permiso.

## Conexión y columnas

Configurar `REPORTS_CONNECTION_STRING` en Compose o `ConnectionStrings__Reports` directamente. Usar credenciales de lectura con acceso al esquema reportes en la base de reportes. La API puede consumir tablas o vistas con estas columnas:

- `reportes.cortes(id, published_at)` usa fecha con zona horaria. Publicar al finalizar la consolidación. Se elige la fecha publicada más reciente y, ante empate, el mayor id.
- `reportes.ventas_linea(corte_id, pedido_id, dia, producto_id, nombre, categoria, unidades, importe)` expone el histórico completo del corte, una fila por línea de pedido pagado válido. `pedido_id` es UUID. Día local de Chile como date, producto_id entero canónico (menor ID del grupo equivalente), nombre normalizado, unidades enteras e importe numérico histórico de la línea. Un pedido tiene un único día de pago.
- `reportes.stock_categoria(corte_id, categoria, unidad, stock)` expone el inventario correspondiente al corte, sin sumar existencias de días diferentes.
- `reportes.exclusiones(corte_id, dia, importe, motivos)` expone un pedido excluido por fila, con el motivo principal primero. `reportes.cortes` agrega `pedidos_sin_fecha` e `importe_sin_fecha`.

El worker debe informar exclusiones y conciliar importes contra el origen según la [ERS](ERS.md#rf-008). Las equivalencias se registran a mano en `reportes.equivalencias`. La categoría es la actual del catálogo, porque el pedido no guarda la histórica. Queda pendiente el alcance de la conciliación con filtros. Esta versión de la API no presupone columnas de conciliación ni calcula utilidades.
