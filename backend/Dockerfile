# Two images from one build: the API (target "api", which also carries the migration
# bundle "efbundle") and the synthetic data generator (target "generator", used once to
# fill an empty database with demo data). Build context: the backend/ folder.
#
# Outside Development the API does not migrate the database itself; it refuses to start
# with pending migrations (PersistenceConfigurationExtensions). Migrations are a separate,
# explicit step: the EF Core migration bundle, run by the "migrate" service of compose.

FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
# Project files first, so the NuGet restore layer is reused while only code changes.
COPY Directory.Build.props ./
COPY src/ForensicGraph.Domain/ForensicGraph.Domain.csproj src/ForensicGraph.Domain/
COPY src/ForensicGraph.Application/ForensicGraph.Application.csproj src/ForensicGraph.Application/
COPY src/ForensicGraph.Infrastructure/ForensicGraph.Infrastructure.csproj src/ForensicGraph.Infrastructure/
COPY src/ForensicGraph.Api/ForensicGraph.Api.csproj src/ForensicGraph.Api/
COPY tools/ForensicGraph.DataGenerator/ForensicGraph.DataGenerator.csproj tools/ForensicGraph.DataGenerator/
RUN dotnet restore src/ForensicGraph.Api/ForensicGraph.Api.csproj \
 && dotnet restore tools/ForensicGraph.DataGenerator/ForensicGraph.DataGenerator.csproj
COPY src/ src/
COPY tools/ tools/
RUN dotnet publish src/ForensicGraph.Api/ForensicGraph.Api.csproj -c Release --no-restore -o /out/api \
 && dotnet publish tools/ForensicGraph.DataGenerator/ForensicGraph.DataGenerator.csproj -c Release --no-restore -o /out/generator
# The bundle needs a connection string to build the DbContext model, not a database.
RUN dotnet tool install --global dotnet-ef --version 9.0.0 \
 && ConnectionStrings__Postgres="Host=unused" /root/.dotnet/tools/dotnet-ef migrations bundle \
      --project src/ForensicGraph.Infrastructure --startup-project src/ForensicGraph.Api \
      --configuration Release -o /out/api/efbundle

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS api
WORKDIR /app
COPY --from=build /out/api ./
# Folder for the Data Protection keys (a volume is mounted here); owned by the non-root user.
RUN mkdir /keys && chown app:app /keys
USER app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DataProtection__KeysPath=/keys
EXPOSE 8080
ENTRYPOINT ["dotnet", "ForensicGraph.Api.dll"]

FROM mcr.microsoft.com/dotnet/runtime:9.0 AS generator
WORKDIR /app
COPY --from=build /out/generator ./
USER app
ENTRYPOINT ["dotnet", "ForensicGraph.DataGenerator.dll"]
