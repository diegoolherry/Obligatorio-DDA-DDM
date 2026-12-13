# Build context: src/Web/Web-App (the Web service Root Directory).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# Restore with the sources present: the SDK adds the package that provides _framework/blazor.web.js
# only when it sees .razor files, so a csproj-only restore publishes an app without it.
COPY Web-App/ Web-App/
RUN dotnet publish Web-App/Web-App.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production
COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080
CMD ASPNETCORE_HTTP_PORTS=${PORT:-8080} exec dotnet Web-App.dll
