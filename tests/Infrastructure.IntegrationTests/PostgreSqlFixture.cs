using Npgsql;
using Testcontainers.PostgreSql;

namespace ResilientOrders.Infrastructure.IntegrationTests;

/// <summary>
///     Um container PostgreSQL por assembly de testes (compartilhado por uma collection do xUnit).
///     Cada chamador recebe o próprio banco, então os testes não dividem dados. Exige Docker.
/// </summary>
public sealed class PostgreSqlFixture : IAsyncLifetime
{
    // Alpine: a imagem menor, com o mesmo PostgreSQL.
    private readonly PostgreSqlContainer _container =
        new PostgreSqlBuilder("postgres:18-alpine").Build();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    /// <summary>Cria um banco vazio e devolve a connection string dele.</summary>
    public async Task<string> CreateDatabaseAsync()
    {
        string databaseName = $"tests_{Guid.NewGuid():N}";

        // CREATE DATABASE não aceita parâmetro para o nome; o nome é gerado aqui, nunca vem de fora.
        await using NpgsqlConnection connection = new(_container.GetConnectionString());
        await connection.OpenAsync();
        await using NpgsqlCommand command = new($"CREATE DATABASE {databaseName}", connection);
        await command.ExecuteNonQueryAsync();

        string connectionString = new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = databaseName
        }.ConnectionString;

        return connectionString;
    }
}

[CollectionDefinition(Name)]
public sealed class PostgreSqlCollection : ICollectionFixture<PostgreSqlFixture>
{
    public const string Name = "PostgreSQL";
}
