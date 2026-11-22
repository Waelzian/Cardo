FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY upstream-echo.csproj .
RUN dotnet restore
COPY . .
RUN dotnet publish -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# appsettings.json 默认绑 localhost:5090，容器内必须显式改到 0.0.0.0:8080。
ENV ASPNETCORE_URLS=http://0.0.0.0:8080 \
    Echo__ListenAddress=0.0.0.0 \
    Echo__ListenPort=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "upstream-echo.dll"]
