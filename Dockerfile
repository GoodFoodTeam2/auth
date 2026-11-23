FROM alpine:3.22 AS build

ARG DOTNET_CHANNEL=10.0

RUN apk add --no-cache \
        bash \
        curl \
        icu-libs \
        krb5-libs \
        libgcc \
        libintl \
        libssl3 \
        libstdc++ \
        zlib \
    && curl --fail --silent --show-error --location \
        https://dot.net/v1/dotnet-install.sh \
        --output /tmp/dotnet-install.sh \
    && bash /tmp/dotnet-install.sh \
        --channel "$DOTNET_CHANNEL" \
        --install-dir /usr/share/dotnet \
        --no-path \
    && rm /tmp/dotnet-install.sh

ENV DOTNET_ROOT=/usr/share/dotnet
ENV PATH="$PATH:/usr/share/dotnet"

WORKDIR /src

COPY ["src/GoodFood.Auth.Api/GoodFood.Auth.Api.csproj", "src/GoodFood.Auth.Api/"]
RUN dotnet restore "src/GoodFood.Auth.Api/GoodFood.Auth.Api.csproj" \
    --runtime linux-musl-x64

COPY . .
WORKDIR /src/src/GoodFood.Auth.Api
RUN dotnet publish "GoodFood.Auth.Api.csproj" \
    --configuration Release \
    --output /app/publish \
    --no-restore \
    --runtime linux-musl-x64 \
    --self-contained true \
    /p:UseAppHost=true

FROM alpine:3.22 AS final
WORKDIR /app

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

RUN apk add --no-cache \
        ca-certificates \
        icu-libs \
        krb5-libs \
        libgcc \
        libintl \
        libssl3 \
        libstdc++ \
        tzdata \
        zlib \
    && addgroup --system app \
    && adduser --system --disabled-password --home /home/app --ingroup app --uid 1654 app \
    && mkdir -p /home/app/.aspnet/DataProtection-Keys \
    && chown -R app:app /home/app/.aspnet

USER app

COPY --from=build /app/publish .

ENTRYPOINT ["./GoodFood.Auth.Api"]
