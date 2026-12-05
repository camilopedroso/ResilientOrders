# syntax=docker/dockerfile:1

# Contexto do build: a raiz do repositório (ver compose.yaml), por causa dos
# arquivos de build compartilhados.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restaura só a partir do .csproj, para esta camada ficar em cache até uma
# dependência mudar.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/PaymentService/ResilientOrders.PaymentService.csproj src/PaymentService/
RUN dotnet restore src/PaymentService/ResilientOrders.PaymentService.csproj

COPY src/PaymentService/ src/PaymentService/
# A pasta .git só serve para o SDK achar o hash do commit, que vai para a
# versão do assembly (1.0.0+<hash>) e dali para o service.version dos traces.
# Fica só neste estágio: a imagem final não a leva.
COPY .git/ .git/
RUN dotnet publish src/PaymentService/ResilientOrders.PaymentService.csproj \
    --configuration Release --no-restore \
    --output /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
# Usuário sem privilégios de root, que as imagens do .NET já trazem.
USER $APP_UID
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "ResilientOrders.PaymentService.dll"]
