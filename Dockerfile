# Multi-stage build for the loyalty API.
# Build with the SDK image, run on the small ASP.NET runtime image.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, so the layer is cached while only source files change.
COPY src/LoyaltyPlatform.Domain/LoyaltyPlatform.Domain.csproj src/LoyaltyPlatform.Domain/
COPY src/LoyaltyPlatform.Application/LoyaltyPlatform.Application.csproj src/LoyaltyPlatform.Application/
COPY src/LoyaltyPlatform.Infrastructure/LoyaltyPlatform.Infrastructure.csproj src/LoyaltyPlatform.Infrastructure/
COPY src/LoyaltyPlatform.Api/LoyaltyPlatform.Api.csproj src/LoyaltyPlatform.Api/
RUN dotnet restore src/LoyaltyPlatform.Api/LoyaltyPlatform.Api.csproj

COPY src/ src/
RUN dotnet publish src/LoyaltyPlatform.Api/LoyaltyPlatform.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

# Render (and most hosts) provide the port to listen on at runtime.
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
ENTRYPOINT ["sh", "-c", "ASPNETCORE_URLS=http://+:${PORT:-8080} exec dotnet LoyaltyPlatform.Api.dll"]
