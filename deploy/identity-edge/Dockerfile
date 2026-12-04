# IdentityEdge 过渡运行镜像：aspnet:10.0 默认缺少 Npgsql 需要的 GSSAPI 运行库。
# Phase 2 由 cardo-auth 取代 IdentityEdge 后随容器一起删除。
FROM mcr.microsoft.com/dotnet/aspnet:10.0

RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
