# The whole product in one image: the API, and the screens it serves.
FROM node:24-slim AS web
WORKDIR /repo/web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY src/ src/
COPY --from=web /repo/src/Mowared.Api/wwwroot src/Mowared.Api/wwwroot
RUN dotnet publish src/Mowared.Api -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "Mowared.Api.dll"]
