-- Esquema de la base de reportes (RF-008). Ejecutar en una base distinta de la transaccional.
BEGIN;

CREATE SCHEMA reportes;

CREATE TABLE reportes.cortes (
    id int GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    hasta timestamptz NOT NULL, -- Límite exclusivo de las ventas incluidas.
    stock_al timestamptz NOT NULL, -- El stock se lee al ejecutar, no a la hora del límite de ventas.
    published_at timestamptz NOT NULL,
    pedidos_reportados int NOT NULL,
    importe_reportado numeric NOT NULL,
    pedidos_excluidos int NOT NULL,
    importe_excluido numeric NOT NULL,
    pedidos_sin_fecha int NOT NULL,
    importe_sin_fecha numeric NOT NULL
);

-- Sin clave por producto: dos productos equivalentes pueden venir en el mismo pedido.
CREATE TABLE reportes.ventas_linea (
    corte_id int NOT NULL REFERENCES reportes.cortes,
    pedido_id uuid NOT NULL,
    dia date NOT NULL,
    producto_id int NOT NULL,
    nombre text NOT NULL,
    categoria text NOT NULL,
    unidades int NOT NULL CHECK (unidades > 0),
    importe numeric NOT NULL CHECK (importe >= 0)
);
CREATE INDEX ON reportes.ventas_linea (corte_id);

CREATE TABLE reportes.stock_categoria (
    corte_id int NOT NULL REFERENCES reportes.cortes,
    categoria text NOT NULL,
    unidad text NOT NULL,
    stock bigint NOT NULL CHECK (stock >= 0),
    PRIMARY KEY (corte_id, categoria, unidad)
);

CREATE TABLE reportes.exclusiones (
    corte_id int NOT NULL REFERENCES reportes.cortes,
    pedido_id uuid NOT NULL,
    dia date NOT NULL,
    importe numeric NOT NULL,
    motivos text[] NOT NULL,
    PRIMARY KEY (corte_id, pedido_id)
);

-- Una persona registra aquí los productos repetidos; el worker no fusiona por parecido de nombres.
CREATE TABLE reportes.equivalencias (
    producto_id int PRIMARY KEY,
    canonico_id int NOT NULL CHECK (canonico_id > 0),
    CHECK (canonico_id < producto_id) -- Se conserva el menor ID y no puede haber ciclos.
);

COMMIT;
