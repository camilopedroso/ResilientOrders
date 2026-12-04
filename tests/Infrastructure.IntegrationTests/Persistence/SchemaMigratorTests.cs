using FluentAssertions;
using ResilientOrders.Infrastructure.Persistence;
using ResilientOrders.Tests.Shared;

namespace ResilientOrders.Infrastructure.IntegrationTests.Persistence;

[Collection(PostgreSqlCollection.Name)]
public sealed class SchemaMigratorTests(PostgreSqlFixture postgreSql)
{
    [Fact]
    [Trait("Category", "Persistence")]
    public async Task MigrateAsync_Should_Apply_Every_Script_Once_And_Create_The_Tables()
    {
        // Arrange
        await using var database =
            await TestDatabase.CreateAsync(postgreSql, migrate: false);
        var migrator = database.CreateMigrator();

        // Act
        var firstRun = await migrator.MigrateAsync(default);
        var secondRun = await migrator.MigrateAsync(default);

        // Assert: a segunda execução não tem nada a fazer, e as tabelas existem
        firstRun.Should().Equal(SchemaMigrator.ScriptNames())
                .And.Contain("0001_create_orders.sql");
        secondRun.Should().BeEmpty();
        (await database.CountAsync("migrations.applied_scripts"))
            .Should().Be(firstRun.Count);
        (await database.CountAsync("orders.orders")).Should().Be(0);
        (await database.CountAsync("orders.order_items")).Should().Be(0);
    }

    [Fact]
    [Trait("Category", "Persistence")]
    public void ScriptNames_Should_Be_Ordered_By_Their_Number()
    {
        // Act
        var names = SchemaMigrator.ScriptNames();

        // Assert
        names.Should().NotBeEmpty()
             .And.BeInAscendingOrder(StringComparer.Ordinal);
        names.Should().OnlyContain(
            name => name.EndsWith(".sql") && char.IsDigit(name[0]));
    }
}
