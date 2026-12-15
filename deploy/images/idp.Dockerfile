# IdP 镜像由仓库根目录作为构建上下文构建：
# docker build -f deploy/images/idp.Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0.402 AS build

WORKDIR /src
ENV DOTNET_CLI_USE_MSBUILD_SERVER=0 \
    DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1

COPY global.json Directory.Build.props ./
COPY src ./src

RUN dotnet publish src/Cardo.IdpHost/Cardo.IdpHost.csproj \
    -c Release -o /app -m:1 -nodeReuse:false -p:UseSharedCompilation=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16

WORKDIR /app
COPY --from=build /app .

ENV ASPNETCORE_URLS=http://0.0.0.0:5081
EXPOSE 5081

ENTRYPOINT ["dotnet", "Cardo.IdpHost.dll"]
