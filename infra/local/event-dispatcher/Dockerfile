# syntax=docker/dockerfile:1
# Build context: the repository root. TypeScript runs through Node's built-in type stripping, so
# there is no build step (research R12).
FROM node:26.13.1-alpine
WORKDIR /app
ENV NODE_ENV=production
# Every workspace manifest is copied so the lockfile matches; only the dispatcher is installed.
COPY package.json package-lock.json ./
COPY frontend/ui-components/package.json frontend/ui-components/
COPY frontend/web/package.json frontend/web/
COPY infra/local/event-dispatcher/package.json infra/local/event-dispatcher/
COPY infra/local/smoke/package.json infra/local/smoke/
RUN npm ci --omit=dev --workspace @teampulse/event-dispatcher && npm cache clean --force
COPY infra/local/event-dispatcher/src/ infra/local/event-dispatcher/src/
# The routing rules and schemas are baked in at build time (research R12). ROUTING_FILE defaults
# to /app/contracts/events/routing.json.
COPY contracts/events/ contracts/events/
USER node
EXPOSE 8080
HEALTHCHECK --interval=5s --timeout=3s --start-period=10s --retries=6 \
  CMD wget -qO- http://localhost:8080/health >/dev/null || exit 1
CMD ["node", "infra/local/event-dispatcher/src/server.ts"]
