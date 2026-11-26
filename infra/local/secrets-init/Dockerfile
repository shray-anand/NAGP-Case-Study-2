# syntax=docker/dockerfile:1
FROM alpine:3.24.4
RUN apk add --no-cache openssl
COPY secrets-init.sh /usr/local/bin/secrets-init.sh
RUN chmod 0755 /usr/local/bin/secrets-init.sh
HEALTHCHECK --interval=2s --timeout=2s --start-period=30s --retries=30 CMD test -f /run/teampulse/done
ENTRYPOINT ["/usr/local/bin/secrets-init.sh"]
