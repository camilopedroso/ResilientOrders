using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace ResilientOrders.Infrastructure.Persistence;

/// <summary>
///     A checagem do banco do <c>/health/ready</c>: um <c>SELECT 1</c> pelo
///     mesmo <see cref="NpgsqlDataSource"/> que o resto da aplicação usa.
/// </summary>
/// <remarks>
///     Por quê: sem o banco, a API não grava nem lê pedidos; mandar tráfego
///     para ela seria mandar requisições que vão falhar.
///     Para que serve: o <c>/health/ready</c> responde 503 quando o banco
///     não responde, e quem distribui o tráfego (o compose, um load
///     balancer, o Kubernetes) para de mandar requisições para esta
///     instância até ela voltar.
///     Onde é usado: registrada no <c>AddInfrastructure</c>, com a tag
///     <see cref="DependencyInjection.ReadinessTag"/>, que o endpoint
///     <c>/health/ready</c> da API filtra.
///     O que acontece numa falha: a exceção (banco fora, senha errada)
///     não é tratada aqui. O serviço de health checks do ASP.NET Core a
///     captura e marca a checagem como Unhealthy, com a exceção junto; o
///     mesmo vale para o timeout do registro.
/// </remarks>
internal sealed class DatabaseHealthCheck(NpgsqlDataSource dataSource)
    : IHealthCheck
{
    // Sem span no trace: a requisição do /health fica fora dos traces
    // (filtro do OpenTelemetrySetup da API), e os spans filhos dela, como
    // este SELECT, são descartados junto.
    private const string Sql = "SELECT 1";

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        // Pega uma conexão do pool, roda o SELECT e a devolve: a mesma
        // ida ao banco que uma requisição faria.
        await using NpgsqlCommand command = dataSource.CreateCommand(Sql);
        await command.ExecuteScalarAsync(cancellationToken);

        HealthCheckResult healthy = HealthCheckResult.Healthy();

        return healthy;
    }
}
