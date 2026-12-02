using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using ResilientOrders.Tests.Shared;

namespace ResilientOrders.Api.IntegrationTests;

/// <summary>
///     Um container PostgreSQL e uma API para o assembly inteiro. A API sobe como no compose
///     (ambiente Development), então aplica os scripts SQL na inicialização, num banco só dela.
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    private readonly PostgreSqlFixture _postgreSql = new();

    public ApiFactory Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _postgreSql.InitializeAsync();
        string connectionString = await _postgreSql.CreateDatabaseAsync();
        Factory = new ApiFactory(connectionString);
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

/// <summary>Roda a API real, em memória, contra o banco de teste.</summary>
public sealed class ApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        // Troca a connection string do appsettings.Development.json (o container do compose) pelo banco de teste.
        builder.UseSetting("ConnectionStrings:Database", connectionString);
        builder.UseSetting("Logging:LogLevel:Default", "Warning");
    }
}
