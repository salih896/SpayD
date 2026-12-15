# Canlı sunucu (Aşama 7d). Depo kökünden derlenir: docker build -f Server/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY Core/ Core/
COPY Server/GameServer/ Server/GameServer/
RUN dotnet publish Server/GameServer -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080 ASPNETCORE_ENVIRONMENT=Production
USER app
ENTRYPOINT ["dotnet", "GameServer.dll"]
