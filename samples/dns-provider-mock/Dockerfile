FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY dns-provider-mock.csproj .
RUN dotnet restore dns-provider-mock.csproj
COPY . .
RUN dotnet publish dns-provider-mock.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://0.0.0.0:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "dns-provider-mock.dll"]
