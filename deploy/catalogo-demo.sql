INSERT INTO products (sku, name, category, presentation, price, stock, image_url)
VALUES
    ('DEMO-MANZANA', 'Manzana roja', 'Frutas y verduras', '1 kg', 1890, 25, '/demo/products/manzana-roja.jpg'),
    ('DEMO-LECHE', 'Leche entera', 'Lácteos', '1 litro', 1190, 18, '/demo/products/leche-entera.jpg'),
    ('DEMO-ARROZ', 'Arroz grano largo', 'Despensa', '1 kg', 1690, 30, '/demo/products/arroz-grano-largo.jpg'),
    ('DEMO-PAN', 'Pan integral', 'Panadería', '500 g', 2490, 12, '/demo/products/pan-integral.jpg'),

    ('DEMO-PLATANO', 'Plátano', 'Frutas y verduras', '1 kg', 1290, 22, '/demo/products/platano.jpg'),
    ('DEMO-NARANJA', 'Naranja para jugo', 'Frutas y verduras', '1 kg', 1790, 0, NULL),
    ('DEMO-TOMATE', 'Tomate larga vida', 'Frutas y verduras', '1 kg', 1890, 16, NULL),
    ('DEMO-PAPA', 'Papa a granel', 'Frutas y verduras', '2 kg', 2890, 20, NULL),
    ('DEMO-ZANAHORIA', 'Zanahoria', 'Frutas y verduras', '1 kg', 1390, 4, NULL),
    ('DEMO-PALTA', 'Palta Hass', 'Frutas y verduras', '1 kg', 4990, 3, NULL),
    ('DEMO-LIMON', 'Limón de Pica', 'Frutas y verduras', '500 g', 1490, 13, NULL),

    ('DEMO-ESPAGUETI', 'Espagueti', 'Despensa', '400 g', 1390, 32, NULL),
    ('DEMO-LENTEJAS', 'Lentejas', 'Despensa', '1 kg', 2590, 18, NULL),
    ('DEMO-AVENA', 'Avena tradicional', 'Despensa', '500 g', 1490, 28, '/demo/products/avena-tradicional.jpg'),
    ('DEMO-SALSA-TOMATE', 'Salsa de tomate', 'Despensa', '200 g', 1390, 0, NULL),
    ('DEMO-ACEITE', 'Aceite de maravilla', 'Despensa', '1 litro', 3190, 24, NULL),
    ('DEMO-AZUCAR', 'Azúcar blanca', 'Despensa', '1 kg', 1590, 15, NULL),
    ('DEMO-ATUN', 'Atún al agua', 'Despensa', '170 g', 2190, 5, NULL),

    ('DEMO-YOGUR', 'Yogur natural', 'Lácteos', '125 g', 650, 24, '/demo/products/yogur-natural.jpg'),
    ('DEMO-GAUDA', 'Queso gauda laminado', 'Lácteos', '250 g', 3490, 4, NULL),
    ('DEMO-MANTEQUILLA', 'Mantequilla con sal', 'Lácteos', '250 g', 2990, 11, NULL),
    ('DEMO-CREMA', 'Crema de leche', 'Lácteos', '200 ml', 1590, 0, NULL),
    ('DEMO-LECHE-SEMI', 'Leche semidescremada', 'Lácteos', '1 litro', 1390, 17, NULL),

    ('DEMO-MARRAQUETA', 'Marraqueta', 'Panadería', '500 g', 1490, 19, NULL),
    ('DEMO-HALLULLA', 'Hallulla', 'Panadería', '500 g', 1690, 8, NULL),
    ('DEMO-TORTILLAS', 'Tortillas de trigo', 'Panadería', '8 unidades', 2590, 0, NULL),
    ('DEMO-PAN-HAMBURGUESA', 'Pan de hamburguesa', 'Panadería', '4 unidades', 2390, 14, NULL),

    ('DEMO-AGUA', 'Agua sin gas', 'Bebidas', '500 ml', 590, 40, '/demo/products/agua-sin-gas.jpg'),
    ('DEMO-COLA', 'Bebida cola', 'Bebidas', '350 ml', 1490, 26, NULL),
    ('DEMO-JUGO-NARANJA', 'Jugo de naranja', 'Bebidas', '1 litro', 1990, 12, NULL),
    ('DEMO-TE-HELADO', 'Té helado de durazno', 'Bebidas', '500 ml', 1590, 2, NULL),
    ('DEMO-AGUA-GAS', 'Agua mineral con gas', 'Bebidas', '1,5 litros', 1390, 31, NULL),

    ('DEMO-CHOCLO', 'Choclo congelado', 'Congelados', '500 g', 2390, 20, '/demo/products/choclo-congelado.jpg'),
    ('DEMO-MIX-VERDURAS', 'Mix de verduras congeladas', 'Congelados', '500 g', 2690, 15, NULL),
    ('DEMO-PAPAS-PREFRITAS', 'Papas prefritas congeladas', 'Congelados', '1 kg', 4490, 9, NULL),
    ('DEMO-POLLO-CONGELADO', 'Pechuga de pollo congelada', 'Congelados', '1 kg', 6490, 0, NULL),

    ('DEMO-LAVALOZA', 'Lavaloza de limón', 'Hogar y limpieza', '750 ml', 2090, 23, '/demo/products/lavaloza-limon.jpg'),
    ('DEMO-DETERGENTE', 'Detergente líquido', 'Hogar y limpieza', '3 litros', 8490, 8, NULL),
    ('DEMO-TOALLA-PAPEL', 'Toalla de papel', 'Hogar y limpieza', '2 rollos', 2990, 7, NULL),
    ('DEMO-BOLSAS-BASURA', 'Bolsas de basura', 'Hogar y limpieza', '10 unidades', 1890, 10, NULL)
ON CONFLICT (sku) DO UPDATE
    SET image_url = EXCLUDED.image_url
    WHERE EXCLUDED.image_url IS NOT NULL
      AND (products.image_url IS NULL OR btrim(products.image_url) = '');
