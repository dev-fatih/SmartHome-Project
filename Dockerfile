FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY SmartHome.Core/SmartHome.Core.csproj SmartHome.Core/
COPY SmartHome.Api/SmartHome.Api.csproj SmartHome.Api/
RUN dotnet restore SmartHome.Api/SmartHome.Api.csproj

COPY SmartHome.Core/ SmartHome.Core/
COPY SmartHome.Api/ SmartHome.Api/
RUN dotnet publish SmartHome.Api/SmartHome.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:5000
ENV SMARTHOME_NO_BROWSER=1
ENV SMARTHOME_DB_PATH=/data/smarthome.db

VOLUME ["/data"]
EXPOSE 5000

ENTRYPOINT ["dotnet", "SmartHome.Api.dll"]
