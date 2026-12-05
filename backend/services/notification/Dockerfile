# syntax=docker/dockerfile:1
# Build context: the backend/ folder (research R15).
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.404-alpine3.24 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY building-blocks/TeamPulse.BuildingBlocks/TeamPulse.BuildingBlocks.csproj building-blocks/TeamPulse.BuildingBlocks/
COPY building-blocks/TeamPulse.BuildingBlocks.DynamoDb/TeamPulse.BuildingBlocks.DynamoDb.csproj building-blocks/TeamPulse.BuildingBlocks.DynamoDb/
COPY services/notification/TeamPulse.Notification.Worker/TeamPulse.Notification.Worker.csproj services/notification/TeamPulse.Notification.Worker/
RUN dotnet restore services/notification/TeamPulse.Notification.Worker/TeamPulse.Notification.Worker.csproj
COPY building-blocks/TeamPulse.BuildingBlocks/ building-blocks/TeamPulse.BuildingBlocks/
COPY building-blocks/TeamPulse.BuildingBlocks.DynamoDb/ building-blocks/TeamPulse.BuildingBlocks.DynamoDb/
COPY services/notification/TeamPulse.Notification.Worker/ services/notification/TeamPulse.Notification.Worker/
RUN dotnet publish services/notification/TeamPulse.Notification.Worker/TeamPulse.Notification.Worker.csproj -c Release -o /app --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-alpine3.24
WORKDIR /app
COPY --from=build /app ./
USER $APP_UID
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=3s --start-period=30s --retries=6 \
  CMD wget -qO- http://localhost:8080/health >/dev/null || exit 1
ENTRYPOINT ["dotnet", "TeamPulse.Notification.Worker.dll"]
