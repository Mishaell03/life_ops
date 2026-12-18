# === BUILD ===
FROM mcr.microsoft.com/dotnet/sdk:10.0-resolute AS build

WORKDIR /src

COPY shared/dotnet/ shared/dotnet/
COPY services/AuthService/ services/AuthService/

RUN dotnet restore services/AuthService/AuthService.csproj

RUN dotnet publish services/AuthService/AuthService.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

# === RUNTIME ===
FROM mcr.microsoft.com/dotnet/aspnet:10.0-resolute AS runtime

WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_HTTP_PORTS=5049

EXPOSE 5049

USER $APP_UID

ENTRYPOINT ["dotnet", "AuthService.dll"]