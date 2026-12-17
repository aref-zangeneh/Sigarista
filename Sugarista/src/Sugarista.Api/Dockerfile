FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy only project/build descriptors first so code edits never invalidate
# the NuGet restore layer cache.
COPY Directory.Build.props global.json ./
COPY src/Sugarista.Domain/Sugarista.Domain.csproj src/Sugarista.Domain/
COPY src/Sugarista.Application/Sugarista.Application.csproj src/Sugarista.Application/
COPY src/Sugarista.Infrastructure/Sugarista.Infrastructure.csproj src/Sugarista.Infrastructure/
COPY src/Sugarista.Api/Sugarista.Api.csproj src/Sugarista.Api/

# The restore source is overridable (e.g. via NUGET_SOURCE in .env) and
# automatically falls back to Microsoft's Azure DevOps NuGet mirror when
# api.nuget.org (Akamai) times out from restricted networks.
ARG NUGET_SOURCE=https://api.nuget.org/v3/index.json
ARG NUGET_FALLBACK_SOURCE=https://pkgs.dev.azure.com/dnceng/public/_packaging/dotnet-public/nuget/v3/index.json
RUN dotnet restore "src/Sugarista.Api/Sugarista.Api.csproj" --source "$NUGET_SOURCE" --disable-parallel \
    || dotnet restore "src/Sugarista.Api/Sugarista.Api.csproj" --source "$NUGET_FALLBACK_SOURCE" --disable-parallel

COPY . .
RUN dotnet publish "src/Sugarista.Api/Sugarista.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl fontconfig libuuid1 \
    && rm -rf /var/lib/apt/lists/*

# SkiaSharp's linux native library calls into libuuid/libfreetype/libfontconfig
# without declaring them as ELF dependencies, so preload them to keep the image
# pipeline (product/menu/asset photos) from failing at first use.
ENV LD_PRELOAD=libuuid.so.1:libfreetype.so.6:libfontconfig.so.1

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Sugarista.Api.dll"]
