# Build from the repository root:  docker build -f Server/Dockerfile -t eclipse-server .
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY Unity/Assets/ECLIPSE/Core Unity/Assets/ECLIPSE/Core
COPY Server Server
RUN dotnet publish Server/Eclipse.Server.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
ENV PORT=8787
EXPOSE 8787
ENTRYPOINT ["dotnet", "Eclipse.Server.dll"]
