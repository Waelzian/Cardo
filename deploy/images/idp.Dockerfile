# IdP 镜像由仓库根目录作为构建上下文构建：
# docker build -f deploy/images/idp.Dockerfile .
FROM node:22.12-alpine AS portal
WORKDIR /src
COPY web/package.json web/package-lock.json ./web/
RUN cd web && npm ci
COPY web ./web
RUN cd web && npm run build:portal

FROM mcr.microsoft.com/dotnet/sdk:10.0.402 AS build

WORKDIR /src
ENV DOTNET_CLI_USE_MSBUILD_SERVER=0 \
    DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1

COPY global.json Directory.Build.props ./
COPY src ./src
COPY --from=portal /src/web/dist/portal ./web/dist/portal

RUN dotnet publish src/Cardo.IdpHost/Cardo.IdpHost.csproj \
    -c Release -o /app -m:1 -nodeReuse:false -p:UseSharedCompilation=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16

WORKDIR /app
COPY --from=build /app .

# Kestrel 按 Idp:ListenAddress 显式监听，容器内必须绑定全部网卡。
ENV Idp__ListenAddress=0.0.0.0
EXPOSE 5081

ENTRYPOINT ["dotnet", "Cardo.IdpHost.dll"]
