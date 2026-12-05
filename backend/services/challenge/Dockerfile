# syntax=docker/dockerfile:1
# Build context: the backend/ folder (research R15).
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.404-alpine3.24 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY building-blocks/TeamPulse.BuildingBlocks/TeamPulse.BuildingBlocks.csproj building-blocks/TeamPulse.BuildingBlocks/
COPY building-blocks/TeamPulse.BuildingBlocks.Persistence/TeamPulse.BuildingBlocks.Persistence.csproj building-blocks/TeamPulse.BuildingBlocks.Persistence/
COPY building-blocks/TeamPulse.BuildingBlocks.DynamoDb/TeamPulse.BuildingBlocks.DynamoDb.csproj building-blocks/TeamPulse.BuildingBlocks.DynamoDb/
COPY services/challenge/TeamPulse.Challenge.Api/TeamPulse.Challenge.Api.csproj services/challenge/TeamPulse.Challenge.Api/
RUN dotnet restore services/challenge/TeamPulse.Challenge.Api/TeamPulse.Challenge.Api.csproj
COPY building-blocks/TeamPulse.BuildingBlocks/ building-blocks/TeamPulse.BuildingBlocks/
COPY building-blocks/TeamPulse.BuildingBlocks.Persistence/ building-blocks/TeamPulse.BuildingBlocks.Persistence/
COPY building-blocks/TeamPulse.BuildingBlocks.DynamoDb/ building-blocks/TeamPulse.BuildingBlocks.DynamoDb/
# The badge catalog is embedded in the service (specs/005-challenges-leaderboards-badges research R8).
COPY services/challenge/badge-rules/ services/challenge/badge-rules/
COPY services/challenge/TeamPulse.Challenge.Api/ services/challenge/TeamPulse.Challenge.Api/
RUN dotnet publish services/challenge/TeamPulse.Challenge.Api/TeamPulse.Challenge.Api.csproj -c Release -o /app --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-alpine3.24
WORKDIR /app
COPY --from=build /app ./
USER $APP_UID
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=3s --start-period=30s --retries=6 \
  CMD wget -qO- http://localhost:8080/health >/dev/null || exit 1
ENTRYPOINT ["dotnet", "TeamPulse.Challenge.Api.dll"]
