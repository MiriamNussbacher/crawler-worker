# Build context: the repository root (docker build -t crawler-worker .)
# The API repo's docker-compose builds this with `build: ../AltevaRCM.Worker`.

# --- build: restore and publish the worker ---
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Project files first, so the restore layer is cached until a csproj changes.
COPY src/Crawler.Worker.Host/Crawler.Worker.Host.csproj src/Crawler.Worker.Host/
COPY src/Crawler.Worker.Domain/Crawler.Worker.Domain.csproj src/Crawler.Worker.Domain/
COPY src/Crawler.Worker.Messages/Crawler.Worker.Messages.csproj src/Crawler.Worker.Messages/
COPY src/Crawler.Worker.Repositories/Crawler.Worker.Repositories.csproj src/Crawler.Worker.Repositories/
COPY src/Crawler.Worker.Services/Crawler.Worker.Services.csproj src/Crawler.Worker.Services/
RUN dotnet restore src/Crawler.Worker.Host/Crawler.Worker.Host.csproj

COPY src/ src/
RUN dotnet publish src/Crawler.Worker.Host/Crawler.Worker.Host.csproj -c Release -o /app/publish --no-restore

# --- worker: the runtime image, running as the image's non-root user ---
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS worker
WORKDIR /app
COPY --from=build /app/publish .
RUN mkdir logs && chown $APP_UID logs
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Crawler.Worker.Host.dll"]
