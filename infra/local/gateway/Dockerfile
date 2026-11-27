# syntax=docker/dockerfile:1
# Build context: the repository root. Builds the component library and the app, then serves the
# static output with nginx (research R8).

FROM node:26.13.1-alpine AS build
WORKDIR /repo
# Every workspace manifest is copied so the lockfile matches; only the frontend ones are installed.
COPY package.json package-lock.json tsconfig.base.json ./
COPY frontend/ui-components/package.json frontend/ui-components/
COPY frontend/web/package.json frontend/web/
COPY infra/local/event-dispatcher/package.json infra/local/event-dispatcher/
COPY infra/local/smoke/package.json infra/local/smoke/
RUN npm ci --include-workspace-root --workspace @teampulse/ui-components --workspace @teampulse/web
COPY frontend/ frontend/
# The app generates its API types from the contracts when it builds (specs/002-identity research R12).
COPY contracts/ contracts/
RUN npm run build -w @teampulse/ui-components && npm run build -w @teampulse/web

FROM nginx:1.30.8-alpine-otel
COPY infra/local/gateway/nginx.conf /etc/nginx/nginx.conf
COPY infra/local/gateway/errors/ /etc/nginx/errors/
COPY --from=build /repo/frontend/web/build/ /usr/share/nginx/html/
# 127.0.0.1, not localhost: busybox wget tries ::1 first and nginx listens on IPv4.
HEALTHCHECK --interval=5s --timeout=3s --start-period=10s --retries=6 \
  CMD wget -qO- http://127.0.0.1/healthz >/dev/null || exit 1
