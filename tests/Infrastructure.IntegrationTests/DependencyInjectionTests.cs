using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ResilientOrders.Application.Common.Interfaces.Payments;
using ResilientOrders.Application.Common.Interfaces.Persistence;
using ResilientOrders.Tests.Shared;

namespace ResilientOrders.Infrastructure.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class DependencyInjectionTests(PostgreSqlFixture postgreSql)
{
    [Fact]
    [Trait("Category", "Persistence")]
    public async Task AddInfrastructure_Should_Migrate_And_Resolve_A_Working_Persistence()
    {
        // Arrange
        string connectionString = await postgreSql.CreateDatabaseAsync();
        await using var provider = BuildProvider(connectionString);

        // Act
        var applied = await provider.MigrateDatabaseAsync();
        await using var scope = provider.CreateAsyncScope();
        var queries = scope.ServiceProvider.GetRequiredService<IOrderQueries>();
        var order = await queries.GetByIdAsync(Guid.NewGuid(), default);

        // Assert
        applied.Should().NotBeEmpty();
        IServiceProvider services = scope.ServiceProvider;
        services.GetRequiredService<IOrderRepository>().Should().NotBeNull();
        services.GetRequiredService<IUnitOfWork>().Should().NotBeNull();
        services.GetRequiredService<IPaymentGateway>().Should().NotBeNull();
        order.Should().BeNull();
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public async Task AddInfrastructure_Should_Fail_Clearly_Without_A_Connection_String()
    {
        // Arrange
        await using var provider = BuildProvider(connectionString: null);

        // Act
        var act = () => provider.MigrateDatabaseAsync();

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage("*'Database'*");
    }

    [Fact]
    [Trait("Category", "Payments")]
    public void AddInfrastructure_Should_Fail_Clearly_Without_The_Payment_Address()
    {
        // Arrange
        using var provider =
            BuildProvider(connectionString: null, paymentBaseAddress: null);

        // Act: o endereço só é lido quando o cliente HTTP é criado
        var act = () => provider.GetRequiredService<IPaymentGateway>();

        // Assert
        act.Should().Throw<InvalidOperationException>()
           .WithMessage("*'PaymentService:BaseAddress'*");
    }

    private static ServiceProvider BuildProvider(
        string? connectionString,
        string? paymentBaseAddress = "http://payment.test/")
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Database"] = connectionString,
                ["PaymentService:BaseAddress"] = paymentBaseAddress
            })
            .Build();

        var services = new ServiceCollection();
        services.AddInfrastructure(configuration);

        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
    }
}
