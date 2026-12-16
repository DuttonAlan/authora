# syntax=docker/dockerfile:1

# Builds the image of Authora:
#   docker build -t authora .
#
# It runs the server. With the command "migrate", it applies the database migrations instead and exits:
#   docker run --rm -e ConnectionStrings__Database=… authora migrate

ARG DOTNET_VERSION=10.0

# The SDK stages run on the build machine's own platform, also for other target platforms: compiling under QEMU
# emulation is many times slower.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:${DOTNET_VERSION} AS restore
WORKDIR /source

# Restore in its own layer, so it is only repeated when a project file changes.
COPY global.json Authora.slnx .editorconfig ./
COPY src/Authora.AdminUi/Authora.AdminUi.csproj src/Authora.AdminUi/
COPY src/Authora.Api/Authora.Api.csproj src/Authora.Api/
COPY src/Authora.Core/Authora.Core.csproj src/Authora.Core/
COPY src/Authora.Infrastructure/Authora.Infrastructure.csproj src/Authora.Infrastructure/
RUN dotnet restore src/Authora.Api/Authora.Api.csproj

# Without a runtime identifier and apphost, the output runs on every architecture.
FROM restore AS build
COPY src/ src/
RUN dotnet publish src/Authora.Api/Authora.Api.csproj --configuration Release --no-restore --output /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:${DOTNET_VERSION} AS runtime
WORKDIR /app

# libgssapi-krb5-2: Npgsql loads it at startup and prints an error without it.
# /var/lib/authora/keys: default directory for Authora:DataProtection:KeysPath; mount a volume here.
RUN apt-get update \
    && apt-get install --yes --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /var/lib/authora/keys \
    && chown "$APP_UID" /var/lib/authora/keys

COPY --from=build /app/publish .

# Plain HTTP on 8080 for a TLS-terminating reverse proxy (see docs/how-to/configure-a-reverse-proxy.md).
# To let Kestrel terminate TLS instead, set ASPNETCORE_URLS and Kestrel__Certificates__Default__*.
ENV ASPNETCORE_HTTP_PORTS=8080 \
    Authora__DataProtection__KeysPath=/var/lib/authora/keys
EXPOSE 8080

USER $APP_UID
ENTRYPOINT ["dotnet", "Authora.Api.dll"]
