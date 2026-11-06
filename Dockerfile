FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Nota de despliegue:
# No hardcodear secretos ni CORS en este Dockerfile.
# Configuracion por entorno via variables de entorno del contenedor.
# Ver guia: DEPLOY_DOCKER_ENV.md

COPY ["GaleriaApi.sln", "./"]
COPY ["GaleriaApi.Api/GaleriaApi.Api.csproj", "GaleriaApi.Api/"]
COPY ["GaleriaApi.Application/GaleriaApi.Application.csproj", "GaleriaApi.Application/"]
COPY ["GaleriaApi.Domain/GaleriaApi.Domain.csproj", "GaleriaApi.Domain/"]
COPY ["GaleriaApi.Infrastructure/GaleriaApi.Infrastructure.csproj", "GaleriaApi.Infrastructure/"]

RUN dotnet restore "GaleriaApi.Api/GaleriaApi.Api.csproj"

COPY . .

RUN dotnet publish "GaleriaApi.Api/GaleriaApi.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Fuentes para los PDF (QuestPDF/SkiaSharp). La imagen base (Ubuntu 24.04) no trae ninguna
# fuente: sin esto el contrato en PDF cambia de aspecto respecto al Word.
#  - fonts-liberation-sans-narrow: Liberation Sans Narrow, métricamente equivalente a Arial Narrow
#    (fuente del contrato original). En Ubuntu 24.04 va en un paquete aparte de fonts-liberation.
#  - fonts-liberation: Liberation Sans (equivalente a Arial) como respaldo.
RUN apt-get update \
    && apt-get install -y --no-install-recommends fontconfig fonts-liberation fonts-liberation-sans-narrow \
    && rm -rf /var/lib/apt/lists/*

EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080

COPY --from=build /app/publish .

# Commit con el que se compiló la imagen (lo pasa el workflow). Se ve con
# docker inspect --format '{{ index .Config.Labels "org.opencontainers.image.revision" }}' <contenedor>
ARG GIT_SHA=desconocido
LABEL org.opencontainers.image.revision=$GIT_SHA \
      org.opencontainers.image.source=https://github.com/ParDeLentesLabs/GaleriaApi

ENTRYPOINT ["dotnet", "GaleriaApi.Api.dll"]
