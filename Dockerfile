FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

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

EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "GaleriaApi.Api.dll"]
