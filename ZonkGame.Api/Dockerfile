# Build context is the root of the repository
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081


# This stage is used to build the service project
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["ZonkGame.Api/ZonkGameApi.csproj", "ZonkGame.Api/"]
COPY ["ZonkGame.DB/ZonkGame.DB.csproj", "ZonkGame.DB/"]
COPY ["ZonkGame.FSM/ZonkGameCore.csproj", "ZonkGame.FSM/"]
COPY ["ZonkGame.AIRPC/ZonkGameAI.RPC.csproj", "ZonkGame.AIRPC/"]
COPY ["ZonkGame.Redis/ZonkGameRedis.csproj", "ZonkGame.Redis/"]
COPY ["ZonkGame.SignalR/ZonkGameSignalR.csproj", "ZonkGame.SignalR/"]
RUN dotnet restore "./ZonkGame.Api/ZonkGameApi.csproj"
COPY . .
WORKDIR "/src/ZonkGame.Api"
RUN dotnet build "./ZonkGameApi.csproj" -c $BUILD_CONFIGURATION -o /app/build

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./ZonkGameApi.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "ZonkGameApi.dll"]
