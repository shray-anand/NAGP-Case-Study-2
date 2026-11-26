#!/bin/sh
# Generates the local secret set once and distributes each consumer's files to its own volume
# (research R7, data-model.md section 10 LocalSecretSet). Never logs a secret value.
set -eu

MASTER=/master
CURRENT="$MASTER/current"
OUT=/out
DONE=/run/teampulse/done
CONSUMERS="postgres identity habit tracking challenge insight"
DB_SERVICES="identity habit tracking challenge"
PUBLIC_KEY_SERVICES="identity habit tracking challenge insight"

log() {
  printf '{"timestamp":"%s","level":"Information","service":"secrets-init","message":"%s"}\n' \
    "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$1"
}

# 32 random bytes, base64url without padding.
password() {
  openssl rand 32 | base64 | tr '+/' '-_' | tr -d '=\n'
}

generate() {
  staging="$(mktemp -d "$MASTER/.staging-XXXXXX")"
  for consumer in $CONSUMERS; do
    mkdir "$staging/$consumer"
  done

  password > "$staging/postgres/superuser_password"
  for svc in $DB_SERVICES; do
    pw="$(password)"
    printf '%s' "$pw" > "$staging/postgres/${svc}_db_password"
    printf '%s' "$pw" > "$staging/$svc/Database__Password"
  done
  unset pw

  openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 \
    -out "$staging/identity/Auth__PrivateKeyPem" 2>/dev/null
  openssl pkey -in "$staging/identity/Auth__PrivateKeyPem" -pubout -out "$staging/public.pem"
  for svc in $PUBLIC_KEY_SERVICES; do
    cp "$staging/public.pem" "$staging/$svc/Auth__PublicKeyPem"
  done
  rm "$staging/public.pem"

  find "$staging" -type f -exec chmod 0444 {} +
  # All-or-nothing: the set becomes visible only through this single rename.
  mv "$staging" "$CURRENT"
}

rm -f "$DONE"
mkdir -p "$MASTER" "$(dirname "$DONE")"

# A staging folder left by an interrupted run is incomplete. Discard it.
find "$MASTER" -mindepth 1 -maxdepth 1 -name '.staging-*' -exec rm -rf {} +

if [ -d "$CURRENT" ]; then
  log "reusing existing local secret set"
else
  generate
  log "generated new local secret set"
fi

# Re-copy on every start, so an interrupted copy repairs itself.
for consumer in $CONSUMERS; do
  dest="$OUT/$consumer"
  mkdir -p "$dest"
  find "$dest" -mindepth 1 -delete
  cp "$CURRENT/$consumer/"* "$dest/"
  chmod 0444 "$dest"/*
  chmod 0755 "$dest"
done
log "local secrets distributed"

touch "$DONE"

# Stay alive so `docker compose up --wait` sees a healthy container (research R7).
trap 'exit 0' TERM INT
while :; do
  sleep 3600 &
  wait $!
done
