-- Solo lectura. Ejecutar antes de modificar el carrito o realizar nuevas compras.
BEGIN READ ONLY;
SET LOCAL TIME ZONE 'America/Santiago';

-- Debe devolver cero antes de abrir el carrito de la demo.
SELECT count(*) AS reservas_activas FROM purchase_orders
WHERE reservation_released_at IS NULL AND (reserved_until > now() OR webpay_started_at IS NOT NULL);

-- PurchasePaymentState.Paid = 2. Sumar pedidos antes de unir las líneas.
SELECT paid_at::date AS dia, count(*) AS pedidos, sum(total) AS ventas_clp,
       avg(total) AS ticket_promedio
FROM purchase_orders WHERE payment_state = 2
GROUP BY GROUPING SETS ((paid_at::date), ()) ORDER BY dia;

SELECT p.category, p.sku, sum(l.quantity) AS unidades,
       sum(l.quantity * l.unit_price) AS ventas_clp
FROM purchase_order_lines l
JOIN purchase_orders o ON o.id = l.order_id
JOIN products p ON p.id = l.product_id
WHERE o.payment_state = 2
GROUP BY GROUPING SETS ((p.category, p.sku), (p.category), ())
ORDER BY grouping(p.category, p.sku), unidades DESC, p.category;

SELECT category, sum(stock) AS stock,
       count(*) FILTER (WHERE stock = 0) AS agotados,
       count(*) FILTER (WHERE stock > 0 AND stock < stock_min) AS bajo_minimo
FROM products GROUP BY GROUPING SETS ((category), ()) ORDER BY category;
COMMIT;
