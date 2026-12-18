BEGIN;
SET LOCAL lock_timeout = '5s';
SET LOCAL statement_timeout = '30s';
SET LOCAL TIME ZONE 'America/Santiago';
SET LOCAL search_path = pg_catalog, public;
DO $$
BEGIN
  IF current_database() <> '__DATABASE__' OR pg_is_in_recovery() THEN
    RAISE EXCEPTION 'Destino incorrecto o réplica';
  END IF;
  IF NOT pg_try_advisory_xact_lock(170038) THEN RAISE EXCEPTION 'Carga en curso'; END IF;
  IF (SELECT array_agg("MigrationId"::text ORDER BY "MigrationId") FROM public."__EFMigrationsHistory")
     IS DISTINCT FROM ARRAY[
      '20261119044839_CrearCuentas','20261119221257_CrearTokensYCorreos',
      '20261120004722_CrearProductos','20261126232324_CrearAuditoriaCuentas',
      '20261127215430_AgregarVersionSesion','20261128204649_CrearCarrito',
      '20261205052255_AgregarStockMinimo','20261206081735_CrearPedidosYReservas',
      '20261206083905_PrepararInicioWebpay','20261207054416_CompletarFlujoWebpay',
      '20261211070312_AgregarDescripcionYUnidadProducto'] THEN
    RAISE EXCEPTION 'Historial EF distinto del revisado. Revisar antes de seguir';
  END IF;
END $$;
LOCK TABLE public.users, public.products, public.purchase_orders, public.purchase_order_lines
  IN SHARE ROW EXCLUSIVE MODE;
__GUARD__

CREATE TEMP TABLE catalog AS SELECT sku,name,category,presentation,price,stock,image_url
FROM public.products WITH NO DATA;
INSERT INTO pg_temp.catalog (sku,name,category,presentation,price,stock,image_url)
VALUES
__CATALOG__;

CREATE TEMP TABLE accounts AS
SELECT ('d00b0000-0000-4000-8000-00000000000'||n)::uuid id,
       lower(first_name)||'.h3@example.invalid' email, first_name, role,
       '+5690000080'||n phone, hash
FROM (VALUES
  (1,'Ana',1,'__HASH1__'),(2,'Bruno',1,'__HASH2__'),
  (3,'Carla',2,'__HASH3__'),(4,'Dario',3,'__HASH4__')
) v(n,first_name,role,hash);

CREATE TEMP TABLE items AS
SELECT ('d00b0001-0000-4000-8000-00000000000'||n)::uuid id, a.id client_id,
       (current_date - days + time '12:00' + n * interval '10 minutes')::timestamptz created,
       state, 'DEMO-'||code sku, qty
FROM (VALUES
 (1,'Ana',7,2,'ARROZ',4),(1,'Ana',7,2,'LECHE',2),
 (2,'Bruno',3,2,'PAN',3),(2,'Bruno',3,2,'AGUA',5),
 (3,'Ana',2,2,'MANZANA',2),(3,'Ana',2,2,'LECHE',2),
 (4,'Bruno',1,2,'ARROZ',3),(4,'Bruno',1,2,'CHOCLO',1),
 (5,'Ana',1,2,'LECHE',2),(5,'Ana',1,2,'PAN',1),
 (6,'Bruno',2,8,'LAVALOZA',2),(7,'Ana',1,3,'AVENA',3)
) v(n,person,days,state,code,qty)
JOIN pg_temp.accounts a ON a.first_name=person;

DO $$
DECLARE
  existing int;
  added int;
  photos int;
BEGIN
  IF (SELECT count(DISTINCT sku) FROM pg_temp.catalog) <> 40 THEN RAISE EXCEPTION 'Catálogo incompleto'; END IF;
  IF EXISTS (SELECT FROM public.products p JOIN pg_temp.catalog c ON upper(trim(p.sku))=c.sku
     WHERE (p.sku,p.name,p.category,p.presentation) IS DISTINCT FROM (c.sku,c.name,c.category,c.presentation))
  THEN RAISE EXCEPTION 'SKU de demostración asociado a otro producto'; END IF;
  IF EXISTS (SELECT FROM public.users u JOIN pg_temp.accounts a
       ON u.id=a.id OR lower(trim(u.email))=a.email OR u.phone=a.phone
       WHERE (u.id,u.email,u.role,u.first_name,u.last_name,u.status,u.phone)
         IS DISTINCT FROM (a.id,a.email,a.role,a.first_name,'Demo',2,a.phone) OR u.deleted_at IS NOT NULL)
  THEN RAISE EXCEPTION 'Identidad en conflicto. No se cambian cuentas ni permisos'; END IF;
  SELECT count(*) INTO existing FROM public.users JOIN pg_temp.accounts USING(id);
  IF existing NOT IN (0,4) OR
    (SELECT count(*) FROM public.purchase_orders WHERE id IN (SELECT id FROM pg_temp.items))
      <> (CASE WHEN existing=0 THEN 0 ELSE 7 END)
  THEN RAISE EXCEPTION 'Carga parcial o colisión de identificadores'; END IF;

  IF existing=0 THEN
    INSERT INTO public.products(sku,name,category,presentation,price,stock,image_url,stock_min,unit_of_measure)
      SELECT c.sku,c.name,c.category,c.presentation,c.price,c.stock,c.image_url,5,'Unidad'
      FROM pg_temp.catalog c WHERE NOT EXISTS (SELECT FROM public.products p WHERE p.sku=c.sku)
      ORDER BY c.sku;
    GET DIAGNOSTICS added = ROW_COUNT;
    UPDATE public.products p SET image_url=c.image_url FROM pg_temp.catalog c
      WHERE c.sku=p.sku AND c.image_url IS NOT NULL AND coalesce(trim(p.image_url),'')='';
    GET DIAGNOSTICS photos = ROW_COUNT;
    INSERT INTO public.users(id,email,first_name,last_name,phone,password_hash,role,status,session_version,created_at)
      SELECT id,email,first_name,'Demo',phone,hash,role,2,gen_random_uuid(),now()-interval '15 days'
      FROM pg_temp.accounts;
    INSERT INTO public.purchase_orders(id,client_id,created_at,reserved_until,total,webpay_started_at,
      payment_state,reservation_released_at,paid_at,confirmation_requested,confirmation_attempted)
      SELECT i.id,client_id,created,created+interval '10 min',sum(c.price*qty),created+interval '10 seconds',
        state,created+interval '1 min',CASE WHEN state=2 THEN created+interval '1 min' END,false,false
      FROM pg_temp.items i JOIN pg_temp.catalog c USING(sku) GROUP BY i.id,client_id,created,state;
    INSERT INTO public.purchase_order_lines(order_id,product_id,sku,name,unit_price,quantity)
      SELECT i.id,p.id,c.sku,c.name,c.price,qty FROM pg_temp.items i
      JOIN pg_temp.catalog c USING(sku) JOIN public.products p USING(sku);
    RAISE NOTICE 'Productos añadidos %, fotos completadas %, cuentas 4, pedidos 7', added,photos;
  ELSE
    RAISE NOTICE 'Carga ya presente. Sin escrituras en las tablas de la tienda';
  END IF;
  IF (SELECT count(*) FROM public.products JOIN pg_temp.catalog USING(sku))<>40 OR
     (SELECT count(*) FROM public.purchase_order_lines WHERE order_id IN (SELECT id FROM pg_temp.items))<>12 OR
     (SELECT count(*) FROM pg_temp.items i JOIN pg_temp.catalog c USING(sku)
      JOIN public.products p USING(sku)
      JOIN public.purchase_order_lines l ON l.order_id=i.id AND l.product_id=p.id
        AND l.sku=c.sku AND l.quantity=i.qty AND l.unit_price=c.price AND l.name=c.name
      JOIN public.purchase_orders o ON o.id=i.id AND o.client_id=i.client_id AND o.payment_state=i.state
        AND o.reservation_released_at IS NOT NULL AND (o.paid_at IS NOT NULL)=(i.state=2)
        AND o.webpay_token IS NULL AND o.next_payment_check_at IS NULL
        AND o.total=(SELECT sum(unit_price*quantity) FROM public.purchase_order_lines WHERE order_id=o.id))<>12
  THEN RAISE EXCEPTION 'Datos de demo incompletos o modificados'; END IF;
  IF (SELECT sum(total) FROM public.purchase_orders WHERE payment_state=2 AND id IN (SELECT id FROM pg_temp.items))
     IS DISTINCT FROM 38050 THEN RAISE EXCEPTION 'Ventas de control incorrectas'; END IF;
END $$;
SELECT count(*) pedidos, sum(total) FILTER (WHERE payment_state=2) ventas_demo_clp
FROM public.purchase_orders WHERE id IN (SELECT id FROM pg_temp.items);
COMMIT;
