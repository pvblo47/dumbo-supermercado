# Worker y base de reportes (RF-008)

El worker lee la base transaccional, consolida y publica un corte en otra base del mismo PostgreSQL. Usa la imagen del backend, pero corre en su propio contenedor. Publica el corte diario desde las 03:00 de Chile, con las ventas hasta la medianoche. Si la VM estuvo apagada, recupera el corte pendiente al volver.

El contenedor está en el perfil `reportes` de Compose: no arranca hasta que se active.

## Probar en local

Desde la raíz, con la base `db` en marcha y las migraciones aplicadas. Reemplazar `dumbo` si `POSTGRES_USER` es otro.

```sh
docker compose exec db createdb -U dumbo dumbo_reportes
docker compose cp deploy/reportes/crear.sql db:/tmp/crear.sql
docker compose exec db psql -U dumbo -d dumbo_reportes -v ON_ERROR_STOP=1 -f /tmp/crear.sql
docker compose --profile reportes up -d --build
```

## Corte manual para la demostración

Incluye las ventas pagadas hasta ese momento. Agregar `--ahora` al mismo programa:

```sh
docker compose --profile reportes run --rm reportes --ahora
```

## Preparar las VM

1. En la VM de BD, crear `dumbo_reportes` y ejecutar `crear.sql` con el administrador.
2. Crear tres usuarios, con claves propias, y darles solo estos permisos.

En la base `dumbo`:

```sql
GRANT SELECT ON products, purchase_orders, purchase_order_lines TO reportes_origen;
```

En la base `dumbo_reportes`:

```sql
GRANT USAGE ON SCHEMA reportes TO reportes_worker, reportes_api;
GRANT SELECT, INSERT ON reportes.cortes, reportes.ventas_linea, reportes.stock_categoria, reportes.exclusiones TO reportes_worker;
GRANT DELETE ON reportes.ventas_linea, reportes.exclusiones TO reportes_worker;
GRANT SELECT ON reportes.equivalencias TO reportes_worker;
GRANT SELECT ON reportes.cortes, reportes.ventas_linea, reportes.stock_categoria, reportes.exclusiones TO reportes_api;
```

3. En el `.env` de la VM backend, completar `REPORTS_SOURCE_CONNECTION_STRING` (`reportes_origen`), `REPORTS_WORKER_CONNECTION_STRING` (`reportes_worker`), `REPORTS_CONNECTION_STRING` (`reportes_api`) y `COMPOSE_PROFILES=reportes`. Levantar con `docker compose up -d`.

## Productos equivalentes

El worker no fusiona por parecido de nombres. Una persona verifica el duplicado y lo registra; el menor ID es el que aparece en los reportes, con su nombre y categoría:

```sql
INSERT INTO reportes.equivalencias (producto_id, canonico_id) VALUES (57, 12);
```

Rige desde el siguiente corte, también para ventas anteriores. Si `canonico_id` no existe en el catálogo, el corte falla, queda el error en el log y sigue visible el corte anterior.

## Revisar un corte

`reportes.cortes` guarda los totales reportados, excluidos y pagados sin fecha. `reportes.exclusiones` indica los pedidos excluidos del último corte y sus motivos. El panel muestra su cantidad, importe y motivo principal en el período elegido. Al publicar se borra el detalle de ventas anterior, porque cada corte contiene todo el histórico; se conservan sus totales y el stock.
