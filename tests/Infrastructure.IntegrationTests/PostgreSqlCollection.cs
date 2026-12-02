using ResilientOrders.Tests.Shared;

namespace ResilientOrders.Infrastructure.IntegrationTests;

[CollectionDefinition(Name)]
public sealed class PostgreSqlCollection : ICollectionFixture<PostgreSqlFixture>
{
    public const string Name = "PostgreSQL";
}
