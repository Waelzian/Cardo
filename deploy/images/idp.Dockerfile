FROM mcr.microsoft.com/dotnet/aspnet:10.0

WORKDIR /app
COPY . .

ENV ASPNETCORE_URLS=http://0.0.0.0:5081
EXPOSE 5081

ENTRYPOINT ["dotnet", "Cardo.IdpHost.dll"]
