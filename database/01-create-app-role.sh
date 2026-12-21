#!/bin/bash
set -euo pipefail

# The official image exports POSTGRES_PASSWORD and init environment variables;
# pass the app secret through psql's environment expansion, not a generated SQL string.
psql --set=ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
  --set=app_password="$LIBRARY_APP_PASSWORD" <<'SQL'
CREATE ROLE library_app LOGIN PASSWORD :'app_password';
SQL

psql --set=ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
  --set=postgres_user="$POSTGRES_USER" <<'SQL'
GRANT CONNECT ON DATABASE library_manager TO library_app;
GRANT USAGE ON SCHEMA public TO library_app;
ALTER DEFAULT PRIVILEGES FOR ROLE :"postgres_user" IN SCHEMA public
  GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO library_app;
ALTER DEFAULT PRIVILEGES FOR ROLE :"postgres_user" IN SCHEMA public
  GRANT USAGE, SELECT ON SEQUENCES TO library_app;
SQL
