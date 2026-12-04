using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ResilientOrders.Tests.Shared;

namespace ResilientOrders.Api.IntegrationTests;

/// <summary>
///     Um container PostgreSQL e uma API para o assembly inteiro. A API sobe
///     como no compose (ambiente Development), então aplica os scripts SQL na
///     inicialização, num banco só dela.
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    private readonly PostgreSqlFixture _postgreSql = new();

    public ApiFactory Factory { get; private set; } = null!;

    public FakePaymentHandler Payment { get; } = new();

    /// <summary>
    ///     O banco da API, para os testes que conferem o que ficou gravado por
    ///     trás de uma resposta.
    /// </summary>
    public string ConnectionString { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _postgreSql.InitializeAsync();
        ConnectionString = await _postgreSql.CreateDatabaseAsync();
        Factory = new ApiFactory(ConnectionString, Payment);
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        await _postgreSql.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "API";
}

/// <summary>
///     Roda a API real, em memória, contra o banco de teste e um Pagamento
///     falso.
/// </summary>
public sealed class ApiFactory(
    string connectionString,
    FakePaymentHandler payment)
    : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        // Troca a connection string do appsettings.Development.json (o
        // container do compose) pelo banco de teste.
        builder.UseSetting("ConnectionStrings:Database", connectionString);
        builder.UseSetting("Logging:LogLevel:Default", "Warning");

        // Os logs ficam guardados em memória, para os testes que conferem o
        // que foi logado: os da própria API e o "Request finished" do
        // ASP.NET Core, que traz o status code de cada resposta, inclusive
        // as que o cliente não chegou a ler (o 499).
        builder.UseSetting("Logging:LogLevel:ResilientOrders", "Information");
        builder.UseSetting(
            "Logging:LogLevel:Microsoft.AspNetCore.Hosting.Diagnostics",
            "Information");
        builder.ConfigureLogging(logging => logging.AddFakeLogging());

        // Todo HttpClient da fábrica (hoje, só o do Pagamento) passa a
        // responder pelo handler falso, em vez de sair para a rede. O endereço
        // do appsettings.Development.json fica, mas nunca é chamado.
        builder.ConfigureTestServices(services =>
            services.ConfigureHttpClientDefaults(client =>
                client.ConfigurePrimaryHttpMessageHandler(() => payment)));
    }
}
