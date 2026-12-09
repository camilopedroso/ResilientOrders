# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restaura só a partir dos .csproj, para esta camada ficar em cache até uma
# dependência mudar.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/Domain/ResilientOrders.Domain.csproj src/Domain/
COPY src/Application/ResilientOrders.Application.csproj src/Application/
COPY src/Infrastructure/ResilientOrders.Infrastructure.csproj src/Infrastructure/
COPY src/Contracts/ResilientOrders.Contracts.csproj src/Contracts/
COPY src/Api/ResilientOrders.Api.csproj src/Api/
RUN dotnet restore src/Api/ResilientOrders.Api.csproj

COPY src/ src/
# A pasta .git e o version.json só servem para o Nerdbank.GitVersioning
# calcular a versão (1.0.<altura>+<hash>), que vai para o service.version dos
# traces. Ficam só neste estágio: a imagem final não os leva.
COPY version.json ./
COPY .git/ .git/
RUN dotnet publish src/Api/ResilientOrders.Api.csproj \
    --configuration Release --no-restore \
    --output /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
# Usuário sem privilégios de root, que as imagens do .NET já trazem.
USER $APP_UID
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "ResilientOrders.Api.dll"]
