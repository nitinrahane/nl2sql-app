-- Demo ecommerce schema for DataLens local demos.
-- Usage:
--   psql -h 127.0.0.1 -U datalens -d datalens_demo -f scripts/seed-demo-postgres.sql

DROP TABLE IF EXISTS order_items CASCADE;
DROP TABLE IF EXISTS orders CASCADE;
DROP TABLE IF EXISTS products CASCADE;
DROP TABLE IF EXISTS customers CASCADE;

CREATE TABLE customers (
  id SERIAL PRIMARY KEY,
  name TEXT NOT NULL,
  email TEXT UNIQUE NOT NULL,
  city TEXT NOT NULL,
  created_at DATE NOT NULL DEFAULT CURRENT_DATE
);

CREATE TABLE products (
  id SERIAL PRIMARY KEY,
  name TEXT NOT NULL,
  category TEXT NOT NULL,
  price NUMERIC(10,2) NOT NULL
);

CREATE TABLE orders (
  id SERIAL PRIMARY KEY,
  customer_id INT NOT NULL REFERENCES customers(id),
  order_date DATE NOT NULL,
  status TEXT NOT NULL
);

CREATE TABLE order_items (
  id SERIAL PRIMARY KEY,
  order_id INT NOT NULL REFERENCES orders(id),
  product_id INT NOT NULL REFERENCES products(id),
  quantity INT NOT NULL,
  unit_price NUMERIC(10,2) NOT NULL
);

INSERT INTO customers (name, email, city, created_at) VALUES
  ('Asha Rao', 'asha@example.com', 'Bengaluru', '2025-01-10'),
  ('Vikram Shah', 'vikram@example.com', 'Mumbai', '2025-02-12'),
  ('Meera Iyer', 'meera@example.com', 'Chennai', '2025-03-05'),
  ('Rohan Das', 'rohan@example.com', 'Delhi', '2025-04-18'),
  ('Priya Nair', 'priya@example.com', 'Kochi', '2025-05-22');

INSERT INTO products (name, category, price) VALUES
  ('Wireless Mouse', 'Accessories', 899.00),
  ('Mechanical Keyboard', 'Accessories', 4499.00),
  ('27" Monitor', 'Displays', 18999.00),
  ('USB-C Hub', 'Accessories', 2499.00),
  ('Laptop Stand', 'Accessories', 1999.00),
  ('Noise Cancelling Headphones', 'Audio', 9999.00);

INSERT INTO orders (customer_id, order_date, status) VALUES
  (1, '2025-06-01', 'completed'),
  (1, '2025-07-14', 'completed'),
  (2, '2025-06-20', 'completed'),
  (3, '2025-08-02', 'shipped'),
  (4, '2025-08-15', 'completed'),
  (5, '2025-09-01', 'pending'),
  (2, '2025-09-12', 'completed'),
  (3, '2025-10-03', 'completed');

INSERT INTO order_items (order_id, product_id, quantity, unit_price) VALUES
  (1, 1, 2, 899.00),
  (1, 4, 1, 2499.00),
  (2, 3, 1, 18999.00),
  (3, 2, 1, 4499.00),
  (3, 5, 1, 1999.00),
  (4, 6, 1, 9999.00),
  (5, 1, 1, 899.00),
  (5, 2, 1, 4499.00),
  (6, 4, 2, 2499.00),
  (7, 3, 1, 18999.00),
  (7, 6, 1, 9999.00),
  (8, 5, 2, 1999.00);
