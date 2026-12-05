#!/bin/sh
# Creates each service's database and login role on RDS, idempotently (D31, R7, FR-024). Run by the
# db-bootstrap task with PGHOST, PGUSER, PGPASSWORD and <SERVICE>_DB_PASSWORD from ECS secrets.
# Never prints a password: they reach psql as variables and are quoted there with :'name'.
# No brace expansions: the script is embedded in a CloudFormation template, which reads them as Fn::Sub.
set -e
[ -n "$PGSSLMODE" ] || PGSSLMODE=require
[ -n "$PGDATABASE" ] || PGDATABASE=postgres
export PGSSLMODE PGDATABASE
set -u

for service in identity habit tracking challenge; do
  role="$service"_svc
  var="$(echo "$service" | tr '[:lower:]' '[:upper:]')"_DB_PASSWORD
  password="$(printenv "$var" || true)"
  if [ -z "$password" ]; then
    echo "db-bootstrap: $var is required" >&2
    exit 1
  fi

  psql -v ON_ERROR_STOP=1 -q -X \
    -v role="$role" -v db="$service" -v password="$password" <<'SQL'
SELECT format('CREATE ROLE %I LOGIN', :'role')
  WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = :'role') \gexec
SELECT format('ALTER ROLE %I WITH LOGIN PASSWORD %L', :'role', :'password') \gexec
-- PostgreSQL 16+: CREATE DATABASE ... OWNER needs the SET option on the owner role. The non-superuser
-- RDS master's automatic membership in a role it creates has SET FALSE, so grant it SET explicitly.
SELECT format('GRANT %I TO %I WITH SET TRUE', :'role', current_user)
  WHERE NOT pg_has_role(current_user, :'role', 'SET') \gexec
SELECT format('CREATE DATABASE %I OWNER %I', :'db', :'role')
  WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = :'db') \gexec
SELECT format('REVOKE CONNECT ON DATABASE %I FROM PUBLIC', :'db') \gexec
SELECT format('GRANT CONNECT ON DATABASE %I TO %I', :'db', :'role') \gexec
SQL
  echo "db-bootstrap: $service ready"
done
