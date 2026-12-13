# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first so the package layer is cached until a project file changes.
COPY Directory.Build.props ./
COPY src/TaskFlow.Api/TaskFlow.Api.csproj src/TaskFlow.Api/
RUN dotnet restore src/TaskFlow.Api/TaskFlow.Api.csproj

COPY src/ src/
RUN dotnet publish src/TaskFlow.Api/TaskFlow.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# The database and token-encryption keys live on a volume so they survive container restarts.
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ConnectionStrings__TaskFlow="Data Source=/app/data/taskflow.db" \
    DataProtection__KeysPath=/app/data/keys
RUN mkdir -p /app/data && chown app:app /app/data
VOLUME /app/data

COPY --from=build /app/publish .
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "TaskFlow.Api.dll"]
