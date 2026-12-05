# syntax=docker/dockerfile:1
# Build context: the repository root. TypeScript runs through Node's built-in type stripping, so
# there is no build step (research R12).
FROM node:26.13.1-alpine
WORKDIR /app
ENV NODE_ENV=production
# Every workspace manifest is copied so the lockfile matches; only the dispatcher is installed,
# together with the Lambda workspaces it hosts in-process (specs/004-event-pipeline-streaks
# research R2, R12; specs/005-challenges-leaderboards-badges research R11; specs/006-insights-manager-view
# research R11).
COPY package.json package-lock.json ./
COPY frontend/ui-components/package.json frontend/ui-components/
COPY frontend/web/package.json frontend/web/
COPY backend/lambdas/shared/package.json backend/lambdas/shared/
COPY backend/lambdas/streak-processor/package.json backend/lambdas/streak-processor/
COPY backend/lambdas/challenge-processor/package.json backend/lambdas/challenge-processor/
COPY backend/lambdas/analytics-aggregator/package.json backend/lambdas/analytics-aggregator/
COPY infra/local/event-dispatcher/package.json infra/local/event-dispatcher/
COPY infra/local/smoke/package.json infra/local/smoke/
RUN npm ci --omit=dev --workspace @teampulse/event-dispatcher && npm cache clean --force
COPY backend/lambdas/shared/src/ backend/lambdas/shared/src/
COPY backend/lambdas/streak-processor/src/ backend/lambdas/streak-processor/src/
COPY backend/lambdas/challenge-processor/src/ backend/lambdas/challenge-processor/src/
# analytics-aggregator imports no rules file at run time (specs/006-insights-manager-view research R5).
COPY backend/lambdas/analytics-aggregator/src/ backend/lambdas/analytics-aggregator/src/
# challenge-processor imports the badge catalog (specs/005-challenges-leaderboards-badges research R8, R11).
COPY backend/services/challenge/badge-rules/ backend/services/challenge/badge-rules/
COPY infra/local/event-dispatcher/src/ infra/local/event-dispatcher/src/
# The routing rules and schemas are baked in at build time (research R12). ROUTING_FILE defaults
# to /app/contracts/events/routing.json. The Lambdas import the event schemas from there too.
COPY contracts/events/ contracts/events/
# The local tables the dispatcher creates at startup (specs/004-event-pipeline-streaks research R10).
COPY infra/local/dynamodb/ infra/local/dynamodb/
USER node
EXPOSE 8080
HEALTHCHECK --interval=5s --timeout=3s --start-period=60s --retries=6 \
  CMD wget -qO- http://127.0.0.1:8080/health >/dev/null || exit 1
CMD ["node", "infra/local/event-dispatcher/src/server.ts"]
