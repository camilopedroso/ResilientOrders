using Npgsql;
using ResilientOrders.Infrastructure.Persistence;
using ResilientOrders.Infrastructure.Persistence.Queries;
using ResilientOrders.Infrastructure.Persistence.Repositories;
using ResilientOrders.Tests.Shared;

namespace ResilientOrders.Infrastructure.IntegrationTests;

/// <summary>
///     Um banco só do teste, com os scripts aplicados, e um relógio que o teste
///     controla.
/// </summary>
internal sealed class TestDatabase : IAsyncDisposable
{
    public static readonly DateTimeOffset Start =
        new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private TestDatabase(NpgsqlDataSource dataSource)
    {
        DataSource = dataSource;
    }

    public NpgsqlDataSource DataSource { get; }

    public TestClock Clock { get; } = new(Start);

    /// <summary>Cria o banco e, se pedido, aplica os scripts.</summary>
    public static async Task<TestDatabase> CreateAsync(
        PostgreSqlFixture postgreSql,
        bool migrate = true)
    {
        string connectionString = await postgreSql.CreateDatabaseAsync();
        TestDatabase database = new(NpgsqlDataSource.Create(connectionString));

        if (migrate)
        {
            await database.CreateMigrator().MigrateAsync(default);
        }

        return database;
    }

    public SchemaMigrator CreateMigrator() => new(DataSource);

    /// <summary>
    ///     A persistência de um escopo: o repositório e a unit of work dividem
    ///     um change set.
    /// </summary>
    public PersistenceScope CreateScope()
    {
        ChangeSet changes = new();

        return new PersistenceScope(new OrderRepository(changes),
                                    new UnitOfWork(DataSource, changes, Clock),
                                    new OrderQueries(DataSource));
    }

    /// <summary>
    ///     Uma contagem de linhas, para conferir o que de fato chegou ao banco.
    /// </summary>
    public async Task<long> CountAsync(string table)
    {
        // O nome da tabela vem só dos testes; um identificador não pode ser
        // parâmetro.
        await using NpgsqlCommand command =
            DataSource.CreateCommand($"SELECT count(*) FROM {table}");
        object? result = await command.ExecuteScalarAsync();

        return (long)result!;
    }

    public ValueTask DisposeAsync() => DataSource.DisposeAsync();
}

internal sealed record PersistenceScope(
    OrderRepository Repository,
    UnitOfWork UnitOfWork,
    OrderQueries Queries);

internal sealed class TestClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; private set; } = start;

    public override DateTimeOffset GetUtcNow() => Now;

    public void Advance(TimeSpan duration) => Now += duration;
}
