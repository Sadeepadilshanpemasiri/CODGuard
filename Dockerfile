FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props ./
COPY CODGuard.Core/CODGuard.Core.csproj CODGuard.Core/
COPY CODGuard.OwnerPortal/CODGuard.OwnerPortal.csproj CODGuard.OwnerPortal/
RUN dotnet restore CODGuard.OwnerPortal/CODGuard.OwnerPortal.csproj
COPY CODGuard.Core/ CODGuard.Core/
COPY CODGuard.OwnerPortal/ CODGuard.OwnerPortal/
RUN dotnet publish CODGuard.OwnerPortal/CODGuard.OwnerPortal.csproj -c Release --no-restore -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled
WORKDIR /app
COPY --from=build /app/publish ./
ENV PORT=8080 ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_FORWARDEDHEADERS_ENABLED=true DOTNET_EnableDiagnostics=0
EXPOSE 8080
ENTRYPOINT ["dotnet", "CODGuard.OwnerPortal.dll"]
