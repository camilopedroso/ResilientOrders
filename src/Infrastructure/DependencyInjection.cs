using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ResilientOrders.Application.Common.Interfaces.Persistence;
using ResilientOrders.Infrastructure.Persistence;
using ResilientOrders.Infrastructure.Persistence.Queries;
using ResilientOrders.Infrastructure.Persistence.Repositories;

namespace ResilientOrders.Infrastructure;

/// <summary>
///     Registra a camada Infrastructure: o relógio e as implementações de persistência
///     (ADO.NET com Npgsql) por trás das abstrações da Application.
/// </summary>
/// <remarks>
///     Chamado pelo <c>Program.cs</c> da API. As implementações são <c>internal</c>: as outras camadas
///     só enxergam as interfaces registradas aqui.
/// </remarks>
public static class DependencyInjection
{
    private const string ConnectionStringName = "Database";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services,
                                                       IConfiguration configuration)
    {
        // O relógio de CreatedAt; os testes o trocam por um controlável.
        services.AddSingleton(TimeProvider.System);

        // Um data source para a aplicação inteira: ele é dono do pool de conexões e da configuração do
        // Npgsql. O container o descarta ao desligar, o que fecha as conexões do pool.
        // O SqlClient não tem um equivalente: lá cada new SqlConnection(connectionString) usa o pool
        // daquela connection string, guardado de forma global.
        services.AddSingleton(CreateDataSource);

        // O change tracker mínimo: o repositório adiciona nele, a unit of work o grava.
        services.AddScoped<ChangeSet>();

        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IOrderQueries, OrderQueries>();

        services.AddTransient<SchemaMigrator>();

        return services;

        // Lida no primeiro uso, e não quando AddInfrastructure roda, para os testes poderem definir a
        // connection string depois.
        NpgsqlDataSource CreateDataSource(IServiceProvider _)
        {
            // O appsettings.json não tem connection string de propósito: cada ambiente informa a sua.
            string connectionString = configuration.GetConnectionString(ConnectionStringName)
                                      ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' não encontrada.");

            return NpgsqlDataSource.Create(connectionString);
        }
    }

    /// <summary>
    ///     Aplica os scripts SQL pendentes. Chamado pelo <c>Program.cs</c> antes de a API começar a
    ///     receber requisições.
    /// </summary>
    /// <returns>Os nomes dos scripts aplicados agora.</returns>
    public static async Task<IReadOnlyList<string>> MigrateDatabaseAsync(this IServiceProvider services,
                                                                         CancellationToken cancellationToken = default)
    {
        SchemaMigrator migrator = services.GetRequiredService<SchemaMigrator>();

        IReadOnlyList<string> applied = await migrator.MigrateAsync(cancellationToken);

        return applied;
    }
}
