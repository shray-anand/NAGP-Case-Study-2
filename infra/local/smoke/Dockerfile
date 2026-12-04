# syntax=docker/dockerfile:1
# Build context: the repository root. Run with `docker compose run --rm smoke [check]`.
# TypeScript runs through Node's built-in type stripping, so there is no build step.
FROM node:26.13.1-alpine
RUN apk add --no-cache postgresql18-client
WORKDIR /app
COPY infra/local/smoke/src/ ./src/
# The event schemas the challenge checks validate against (specs/005-challenges-leaderboards-badges tasks T043).
COPY contracts/events/ ./contracts/events/
ENTRYPOINT ["node", "src/main.ts"]
CMD ["all"]
