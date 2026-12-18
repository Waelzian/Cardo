# 控制面镜像由仓库根目录作为构建上下文构建：
# docker build -f deploy/images/host.Dockerfile .
FROM node:22.12-alpine AS panel
WORKDIR /src
COPY web/package.json web/package-lock.json ./web/
RUN cd web && npm ci
COPY web ./web
RUN cd web && npm run build:panel

FROM mcr.microsoft.com/dotnet/sdk:10.0.402 AS build

WORKDIR /src
ENV DOTNET_CLI_USE_MSBUILD_SERVER=0 \
    DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1

COPY global.json Directory.Build.props ./
COPY proto ./proto
COPY src ./src
COPY --from=panel /src/web/dist/panel ./web/dist/panel

RUN dotnet publish src/Cardo.Host/Cardo.Host.csproj \
    -c Release -o /app -m:1 -nodeReuse:false -p:UseSharedCompilation=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16

WORKDIR /app
COPY --from=build /app .
RUN mkdir -p /var/lib/cardo/keys /app/recordings /app/agent-releases

# Kestrel 按 Platform:ListenAddress / AgentListenAddress 显式监听，容器内必须绑定全部网卡。
ENV Platform__ListenAddress=0.0.0.0 \
    Platform__ListenPort=5080 \
    Platform__AgentListenAddress=0.0.0.0 \
    Platform__AgentListenPort=5443 \
    DataProtection__KeysPath=/var/lib/cardo/keys
EXPOSE 5080 5443

ENTRYPOINT ["dotnet", "Cardo.Host.dll"]
