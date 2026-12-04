using Npgsql;
using Testcontainers.PostgreSql;

namespace ResilientOrders.Tests.Shared;

/// <summary>
///     Um container PostgreSQL por assembly de testes (compartilhado por uma
///     collection do xUnit). Cada chamador recebe o próprio banco, então os
///     testes não dividem dados. Exige Docker.
/// </summary>
/// <remarks>Incluído por link nos projetos de testes de integração.</remarks>
public sealed class PostgreSqlFixture : IAsyncLifetime
{
    // A mesma imagem do compose.yaml. Alpine: a imagem menor, com o mesmo
    // PostgreSQL.
    private readonly PostgreSqlContainer _container =
        new PostgreSqlBuilder("postgres:18-alpine").Build();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    /// <summary>
    ///     Cria um banco vazio e devolve a connection string dele.
    /// </summary>
    public async Task<string> CreateDatabaseAsync()
    {
        string databaseName = $"tests_{Guid.NewGuid():N}";

        // CREATE DATABASE não aceita parâmetro para o nome; o nome é gerado
        // aqui, nunca vem de fora.
        string serverConnectionString = _container.GetConnectionString();
        await using NpgsqlConnection connection = new(serverConnectionString);
        await connection.OpenAsync();
        await using NpgsqlCommand command =
            new($"CREATE DATABASE {databaseName}", connection);
        await command.ExecuteNonQueryAsync();

        string connectionString =
            new NpgsqlConnectionStringBuilder(serverConnectionString)
            {
                Database = databaseName
            }.ConnectionString;

        return connectionString;
    }
}
