FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["src/GoodFood.Auth.Api/GoodFood.Auth.Api.csproj", "src/GoodFood.Auth.Api/"]
RUN dotnet restore "src/GoodFood.Auth.Api/GoodFood.Auth.Api.csproj"

COPY . .
WORKDIR /src/src/GoodFood.Auth.Api
RUN dotnet publish "GoodFood.Auth.Api.csproj" \
    --configuration Release \
    --output /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

RUN mkdir -p /home/app/.aspnet/DataProtection-Keys \
    && chown -R app:app /home/app/.aspnet

USER $APP_UID

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "GoodFood.Auth.Api.dll"]
