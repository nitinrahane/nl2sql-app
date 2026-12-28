#!/usr/bin/env bash
# Build a local large Postgres fixture for DataLens.
# Usage: ./scripts/seed-large-postgres.sh
# Connection: Host=127.0.0.1;Port=5432;Database=datalens_large;Username=datalens;Password=datalens
set -euo pipefail

DB_NAME="${LARGE_DB_NAME:-datalens_large}"
DB_USER="${LARGE_DB_USER:-datalens}"
DB_PASSWORD="${LARGE_DB_PASSWORD:-datalens}"

if [[ "$DB_NAME" != "datalens_large" && "${CONFIRM_LARGE_SEED:-}" != "yes" ]]; then
  echo "Refusing to reset schemas in ${DB_NAME}. Use datalens_large or set CONFIRM_LARGE_SEED=yes."
  exit 1
fi

sql_literal() {
  printf "'%s'" "${1//\'/\'\'}"
}

sql_ident() {
  printf '"%s"' "${1//\"/\"\"}"
}

DB_IDENT="$(sql_ident "$DB_NAME")"
USER_IDENT="$(sql_ident "$DB_USER")"
PASSWORD_LITERAL="$(sql_literal "$DB_PASSWORD")"
DB_LITERAL="$(sql_literal "$DB_NAME")"
USER_LITERAL="$(sql_literal "$DB_USER")"

sudo -u postgres psql -v ON_ERROR_STOP=1 <<SQL
DO \$\$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = ${USER_LITERAL}) THEN
    CREATE ROLE ${USER_IDENT} LOGIN PASSWORD ${PASSWORD_LITERAL};
  END IF;
END
\$\$;
SELECT 'CREATE DATABASE ${DB_IDENT} OWNER ${USER_IDENT}'
WHERE NOT EXISTS (SELECT 1 FROM pg_database WHERE datname = ${DB_LITERAL})\gexec
SQL

if ! PGPASSWORD="$DB_PASSWORD" psql -h 127.0.0.1 -U "$DB_USER" -d "$DB_NAME" -c 'SELECT 1' >/dev/null 2>&1; then
  echo "Role ${DB_USER} did not accept the configured password. The existing role password was left unchanged."
  exit 1
fi

sudo -u postgres psql -d "$DB_NAME" -v ON_ERROR_STOP=1 <<'SQL'
DROP SCHEMA IF EXISTS sales CASCADE;
DROP SCHEMA IF EXISTS catalog CASCADE;
DROP SCHEMA IF EXISTS crm CASCADE;
DROP SCHEMA IF EXISTS finance CASCADE;
DROP SCHEMA IF EXISTS ops CASCADE;
DROP SCHEMA IF EXISTS hr CASCADE;

CREATE SCHEMA crm;
CREATE SCHEMA catalog;
CREATE SCHEMA sales;
CREATE SCHEMA finance;
CREATE SCHEMA ops;
CREATE SCHEMA hr;

CREATE TABLE crm.customers (
  id integer PRIMARY KEY,
  name text NOT NULL,
  city text NOT NULL,
  segment text NOT NULL,
  signup_date date NOT NULL
);

CREATE TABLE catalog.products (
  id integer PRIMARY KEY,
  name text NOT NULL,
  category text NOT NULL,
  unit_price numeric(12,2) NOT NULL
);

CREATE TABLE sales.orders (
  id integer PRIMARY KEY,
  customer_id integer NOT NULL REFERENCES crm.customers(id),
  order_date date NOT NULL,
  status text NOT NULL,
  total_amount numeric(12,2) NOT NULL
);

CREATE TABLE sales.order_items (
  id integer PRIMARY KEY,
  order_id integer NOT NULL REFERENCES sales.orders(id),
  product_id integer NOT NULL REFERENCES catalog.products(id),
  quantity integer NOT NULL,
  line_amount numeric(12,2) NOT NULL
);

INSERT INTO crm.customers (id, name, city, segment, signup_date)
SELECT g,
       'Customer ' || g,
       (ARRAY['Mumbai','Delhi','Pune','Bengaluru','Chennai'])[1 + (g % 5)],
       (ARRAY['consumer','smb','enterprise','midmarket'])[1 + (g % 4)],
       DATE '2022-01-01' + (g % 1000)
FROM generate_series(1, 200000) AS g;

INSERT INTO catalog.products (id, name, category, unit_price)
SELECT g,
       'Product ' || g,
       (ARRAY['Hardware','Software','Service','Supply'])[1 + (g % 4)],
       (10 + (g % 500))::numeric(12,2)
FROM generate_series(1, 20000) AS g;

INSERT INTO sales.orders (id, customer_id, order_date, status, total_amount)
SELECT g,
       1 + (g % 200000),
       DATE '2024-01-01' + (g % 700),
       (ARRAY['completed','completed','completed','pending','cancelled'])[1 + (g % 5)],
       (20 + (g % 900))::numeric(12,2)
FROM generate_series(1, 1500000) AS g;

INSERT INTO sales.order_items (id, order_id, product_id, quantity, line_amount)
SELECT g,
       1 + ((g - 1) / 2),
       1 + (g % 20000),
       1 + (g % 5),
       (15 + (g % 400))::numeric(12,2)
FROM generate_series(1, 3000000) AS g;

CREATE INDEX ix_orders_customer ON sales.orders (customer_id);
CREATE INDEX ix_orders_date ON sales.orders (order_date);
CREATE INDEX ix_items_order ON sales.order_items (order_id);
CREATE INDEX ix_items_product ON sales.order_items (product_id);

DO $$
DECLARE
  schema_name text;
  i integer;
  col text;
BEGIN
  FOREACH schema_name IN ARRAY ARRAY['sales','catalog','crm','finance','ops','hr']
  LOOP
    FOR i IN 1..40 LOOP
      col := 'CREATE TABLE ' || schema_name || '.archive_' || lpad(i::text, 3, '0') || ' (id integer PRIMARY KEY';
      FOR c IN 1..18 LOOP
        col := col || ', metric_' || c || ' numeric(12,2), label_' || c || ' text';
      END LOOP;
      EXECUTE col || ')';
      EXECUTE format(
        'INSERT INTO %I.archive_%s (id, metric_1, label_1) SELECT g, g, %L FROM generate_series(1, 200) g',
        schema_name,
        lpad(i::text, 3, '0'),
        schema_name
      );
    END LOOP;
  END LOOP;
END $$;

SQL

sudo -u postgres psql -d "$DB_NAME" -v ON_ERROR_STOP=1 <<SQL
GRANT CONNECT ON DATABASE ${DB_IDENT} TO ${USER_IDENT};
GRANT USAGE ON SCHEMA sales, catalog, crm, finance, ops, hr TO ${USER_IDENT};
GRANT SELECT ON ALL TABLES IN SCHEMA sales, catalog, crm, finance, ops, hr TO ${USER_IDENT};
SQL

echo "Seeded ${DB_NAME} for role ${DB_USER}."
chmod +x scripts/seed-large-postgres.sh 2>/dev/null || true
