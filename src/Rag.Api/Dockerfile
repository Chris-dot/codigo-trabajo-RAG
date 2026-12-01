# Build from the repository root:
#   docker build -f src/Rag.Api/Dockerfile .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first so the package layer is cached until a .csproj changes.
COPY global.json Directory.Build.props ./
COPY src/Rag.Api/Rag.Api.csproj src/Rag.Api/
COPY src/Rag.Core/Rag.Core.csproj src/Rag.Core/
COPY src/Rag.Infrastructure/Rag.Infrastructure.csproj src/Rag.Infrastructure/
RUN dotnet restore src/Rag.Api/Rag.Api.csproj

COPY src/ src/
RUN dotnet publish src/Rag.Api/Rag.Api.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

# Chiseled: minimal Ubuntu image, no shell or package manager, runs as non-root.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled AS final
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "Rag.Api.dll"]
