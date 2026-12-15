using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ResilientOrders.Application.Common.Interfaces.Payments;
using ResilientOrders.Application.Common.Interfaces.Persistence;
using ResilientOrders.Infrastructure.Payments;
using ResilientOrders.Infrastructure.Persistence;
using ResilientOrders.Infrastructure.Persistence.Queries;
using ResilientOrders.Infrastructure.Persistence.Repositories;

namespace ResilientOrders.Infrastructure;

/// <summary>
///     Registra a camada Infrastructure: o relógio, as implementações de
///     persistência (ADO.NET com Npgsql) e o cliente HTTP do Pagamento, por
///     trás das abstrações da Application.
/// </summary>
/// <remarks>
///     Chamado pelo <c>Program.cs</c> da API. As implementações são
///     <c>internal</c>: as outras camadas só enxergam as interfaces registradas
///     aqui.
/// </remarks>
public static class DependencyInjection
{
    private const string ConnectionStringName = "Database";

    // O endereço do Pagamento: http://localhost:5140 no
    // appsettings.Development.json (dotnet run) e http://payment:8080 no
    // compose (o nome do serviço na rede do Docker).
    private const string PaymentBaseAddressKey = "PaymentService:BaseAddress";

    /// <summary>
    ///     A tag das checagens do <c>/health/ready</c>: o endpoint da API roda
    ///     só as checagens que a têm.
    /// </summary>
    public const string ReadinessTag = "ready";

    // Um banco travado vira Unhealthy neste prazo, em vez de prender a
    // checagem pelos 15 s do timeout de conexão do Npgsql.
    private static readonly TimeSpan DatabaseCheckTimeout =
        TimeSpan.FromSeconds(5);

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // O relógio de CreatedAt; os testes o trocam por um controlável.
        services.AddSingleton(TimeProvider.System);

        // Um data source para a aplicação inteira: ele é dono do pool de
        // conexões e da configuração do Npgsql. O container o descarta ao
        // desligar, o que fecha as conexões do pool. O SqlClient não tem um
        // equivalente: lá cada new SqlConnection(connectionString) usa o pool
        // daquela connection string, guardado de forma global.
        services.AddSingleton(CreateDataSource);

        // O change tracker mínimo: o repositório adiciona nele, a unit of work
        // o grava.
        services.AddScoped<ChangeSet>();

        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IOrderQueries, OrderQueries>();

        services.AddTransient<SchemaMigrator>();

        // A checagem do banco, só no /health/ready. O Pagamento fica de
        // fora: se ele caísse, todas as instâncias dos Pedidos
        // ficariam "não prontas" ao mesmo tempo e sairiam do ar, inclusive
        // para o GET do pedido, que não precisa dele. A queda do Pagamento
        // é tratada na chamada (503 Payment.Unavailable).
        services.AddHealthChecks()
                .AddCheck<DatabaseHealthCheck>(
                    "database",
                    tags: [ReadinessTag],
                    timeout: DatabaseCheckTimeout);

        // Typed client: o IHttpClientFactory entrega ao PaymentGateway um
        // HttpClient já com o endereço do Pagamento e reaproveita as conexões
        // entre as requisições. Nenhuma proteção (timeout próprio, retry,
        // circuit breaker) por enquanto: é o passo 1, que mostra o problema.
        services.AddHttpClient<IPaymentGateway, PaymentGateway>(
                    ConfigurePaymentClient)
                // Os logs padrão do IHttpClientFactory ("Sending HTTP
                // request...") saem deste cliente: o
                // PaymentHttpLoggingHandler já loga cada chamada, com os
                // corpos, e a mesma chamada não aparece duas vezes.
                .RemoveAllLoggers()
                .AddHttpMessageHandler<PaymentHttpLoggingHandler>();

        // Um handler novo para cada pipeline de HttpClient que o factory
        // monta; por isso Transient.
        services.AddTransient<PaymentHttpLoggingHandler>();

        return services;

        // Como a connection string, lido no primeiro uso, para os testes
        // poderem trocar o endereço depois.
        void ConfigurePaymentClient(HttpClient client)
        {
            string baseAddress = configuration[PaymentBaseAddressKey]
                ?? throw new InvalidOperationException(
                    $"Configuração '{PaymentBaseAddressKey}' não encontrada.");

            client.BaseAddress = new Uri(baseAddress);
        }

        // Lida no primeiro uso, e não quando AddInfrastructure roda, para os
        // testes poderem definir a connection string depois.
        NpgsqlDataSource CreateDataSource(IServiceProvider _)
        {
            // O appsettings.json não tem connection string de propósito: cada
            // ambiente informa a sua.
            string connectionString =
                configuration.GetConnectionString(ConnectionStringName)
                ?? throw new InvalidOperationException(
                    $"Connection string '{ConnectionStringName}' "
                    + "não encontrada.");

            // O builder, e não NpgsqlDataSource.Create, para dar nome aos
            // spans do banco (INSERT orders.orders, no lugar de "postgresql").
            NpgsqlDataSourceBuilder builder = new(connectionString);
            builder.ConfigureTracing(DatabaseTracing.Configure);

            return builder.Build();
        }
    }

    /// <summary>
    ///     Aplica os scripts SQL pendentes. Chamado pelo <c>Program.cs</c>
    ///     antes de a API começar a receber requisições.
    /// </summary>
    /// <returns>Os nomes dos scripts aplicados agora.</returns>
    public static async Task<IReadOnlyList<string>> MigrateDatabaseAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        SchemaMigrator migrator = services.GetRequiredService<SchemaMigrator>();

        IReadOnlyList<string> applied =
            await migrator.MigrateAsync(cancellationToken);

        return applied;
    }
}
