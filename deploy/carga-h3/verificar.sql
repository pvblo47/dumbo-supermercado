\set ON_ERROR_STOP on
BEGIN READ ONLY;
SET LOCAL TIME ZONE 'America/Santiago';
SELECT current_database(),pg_is_in_recovery() AS replica;
SELECT count(*) AS migraciones FROM public."__EFMigrationsHistory";
SELECT role,status,count(*) FROM public.users GROUP BY role,status ORDER BY role,status;
SELECT count(*) productos,count(nullif(trim(image_url),'')) con_imagen,
       count(*) FILTER (WHERE stock=0) agotados FROM public.products;
SELECT count(*) AS pedidos_demo,
       count(*) FILTER (WHERE payment_state=2) AS pagados,
       sum(total) FILTER (WHERE payment_state=2) AS ventas_clp,
       count(*) FILTER (WHERE reservation_released_at IS NULL) AS reservas_abiertas
FROM public.purchase_orders WHERE id::text LIKE 'd00b0001-0000-4000-8000-00000000000_';
SELECT o.paid_at::date AS dia, count(DISTINCT o.id) AS pedidos, sum(l.quantity) unidades,
       sum(l.quantity*l.unit_price) CLP
FROM public.purchase_orders o JOIN public.purchase_order_lines l ON l.order_id=o.id
WHERE o.id::text LIKE 'd00b0001-0000-4000-8000-00000000000_' AND o.payment_state=2
GROUP BY GROUPING SETS ((o.paid_at::date),()) ORDER BY dia;
SELECT count(*) correos_totales FROM public.email_outbox;
SELECT application_name,state,sync_state,pg_wal_lsn_diff(pg_current_wal_lsn(),replay_lsn) AS bytes
FROM pg_stat_replication WHERE NOT pg_is_in_recovery();
COMMIT;
