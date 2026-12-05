FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/PriorAuth.Api/PriorAuth.Api.csproj src/PriorAuth.Api/
RUN dotnet restore src/PriorAuth.Api/PriorAuth.Api.csproj
COPY src/ src/
RUN dotnet publish src/PriorAuth.Api/PriorAuth.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "PriorAuth.Api.dll"]
