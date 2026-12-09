# FIN-024: imagen de la API para Railway. Contexto de build: src/Api/API-Berruti (Root Directory del servicio).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY API-Berruti/API-Berruti.csproj API-Berruti/
RUN dotnet restore API-Berruti/API-Berruti.csproj
COPY API-Berruti/ API-Berruti/
RUN dotnet publish API-Berruti/API-Berruti.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production
COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080
# Railway inyecta PORT; HTTP plano dentro del contenedor porque el proxy de Railway termina HTTPS (FIN-024 S7).
CMD ASPNETCORE_HTTP_PORTS=${PORT:-8080} exec dotnet API-Berruti.dll
