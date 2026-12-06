INSERT INTO products (sku, name, category, presentation, price, stock, image_url)
VALUES
    ('DEMO-MANZANA', 'Manzana roja', 'Frutas y verduras', '1 kg', 1890, 25, '/demo/products/manzana-roja.jpg'),
    ('DEMO-LECHE', 'Leche entera', 'Lácteos', '1 litro', 1190, 18, '/demo/products/leche-entera.jpg'),
    ('DEMO-ARROZ', 'Arroz grano largo', 'Despensa', '1 kg', 1690, 30, '/demo/products/arroz-grano-largo.jpg'),
    ('DEMO-PAN', 'Pan integral', 'Panadería', '500 g', 2490, 12, '/demo/products/pan-integral.jpg')
ON CONFLICT (sku) DO UPDATE
    SET image_url = EXCLUDED.image_url
    WHERE products.image_url IS NULL OR btrim(products.image_url) = '';
