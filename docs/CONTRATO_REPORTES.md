# RF-008 · Contrato de lectura propuesto

Pablo implementa la API y prepara las migraciones. Gustavo y Juan deben confirmar la forma de los cortes antes de crear tablas. Alonso puede integrar las respuestas siguientes en el panel.

## Panel de administración

GET con JWT de Administrador. El prefijo es `/api/admin/reports`. Las ventas aceptan `from` y `to` en formato AAAA-MM-DD, ambos inclusive, y `category` con el nombre exacto. Sin fechas se consulta todo el histórico publicado. El stock admite solo categoría y refleja el último corte completo.

Ejemplo de `/summary?from=2026-12-01&to=2026-12-12` con datos ilustrativos en CLP

```json
{"corte":"2026-12-13T06:00:00+00:00","filasInvalidasDelCorte":0,"sinDatos":false,"mensaje":null,"datos":{
  "ventas":10000,"pedidos":2,"ticketPromedio":5000,"unidadesPromedio":2.5,
  "pedidosPorDia":[{"dia":"2026-12-12","pedidos":2}]
}}
```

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

`filasInvalidasDelCorte` cuenta filas descartadas por la API en el último corte antes del filtro de fecha o categoría, de ventas o de stock según la consulta. Si supera cero, indicar que hay datos incompletos. En ventas se descartan líneas individuales sin pedido, día, producto positivo, nombre o categoría, con unidades no positivas o importes ausentes, negativos o no finitos. En inventario se requiere categoría, unidad y stock no negativo. El cero es válido para stock.

El worker debe entregar solo ventas pagadas, unificar identificadores, asegurar un día por pedido e informar sus propias exclusiones. La API no puede inferir esos datos ni verificar la conciliación con el origen desde esta interfaz. El modelo definitivo queda pendiente de confirmación del equipo.

## Prueba aislada

Con `DUMBO_TEST_DATABASE` apuntando exclusivamente a PostgreSQL de pruebas, ejecutar `dotnet test backend/Dumbo.sln --filter FullyQualifiedName~ReportEndpointTests`. El usuario de pruebas requiere CREATEDB para crear y retirar una base auxiliar con datos simulados. La cuenta de lectura de la aplicación no requiere ese permiso.

## Conexión y columnas

Configurar `REPORTS_CONNECTION_STRING` en Compose o `ConnectionStrings__Reports` directamente. Usar credenciales de lectura con acceso al esquema reportes en la base de reportes. La API puede consumir tablas o vistas con estas columnas:

- `reportes.cortes(id, published_at)` usa fecha con zona horaria. Publicar al finalizar la consolidación. Se elige la fecha publicada más reciente y, ante empate, el mayor id.
- `reportes.ventas_linea(corte_id, pedido_id, dia, producto_id, nombre, categoria, unidades, importe)` expone el histórico completo del corte, una fila por línea válida de pedido pagado. Día local de Chile como date, producto_id entero canónico, nombre normalizado, unidades enteras e importe numérico histórico de la línea. Un pedido tiene un único día de pago.
- `reportes.stock_categoria(corte_id, categoria, unidad, stock)` expone el inventario correspondiente al corte, sin sumar existencias de días diferentes.

Si el worker guarda incrementos diarios, una vista debe reconstruir el histórico visible por corte o habrá que adaptar la consulta antes de integrarlo. Evitar copiar físicamente todo el historial por cada ejecución. El worker debe informar exclusiones y conciliar importes contra el origen según el [ERS](ERS.md#rf-008).
