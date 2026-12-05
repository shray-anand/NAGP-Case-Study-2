#!/bin/sh
# Runs once, when the postgres volume is first initialised. Creates one database and one owner
# user per service, and lets only that user connect (FR-003). Passwords come from the files that
# secrets-init distributes. This script may be sourced by the image's entrypoint, so it doesn't
# change shell options or exit.

create_service_database() {
  svc="$1"
  psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname postgres \
    --set=db="$svc" \
    --set=role="${svc}_svc" \
    --set=pw="$(cat "/run/secrets/teampulse/${svc}_db_password")" <<'SQL'
CREATE ROLE :"role" LOGIN PASSWORD :'pw';
CREATE DATABASE :"db" OWNER :"role";
REVOKE CONNECT ON DATABASE :"db" FROM PUBLIC;
GRANT CONNECT ON DATABASE :"db" TO :"role";
SQL
}

for svc in identity habit tracking challenge; do
  create_service_database "$svc"
done
