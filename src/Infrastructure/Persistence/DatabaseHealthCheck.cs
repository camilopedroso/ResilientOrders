using System.Diagnostics;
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
///     <c>/health/ready</c> da API filtra. O .NET também a roda a cada 10 s
///     em segundo plano, para o log das mudanças de saúde.
///     O que acontece numa falha: a exceção (banco fora, senha errada)
///     não é tratada aqui. O serviço de health checks do ASP.NET Core a
///     captura e marca a checagem como Unhealthy, com a exceção junto; o
///     mesmo vale para o timeout do registro.
/// </remarks>
internal sealed class DatabaseHealthCheck(NpgsqlDataSource dataSource)
    : IHealthCheck
{
    private const string Sql = "SELECT 1";

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        using Activity untraced = StartUntracedScope();

        // Pega uma conexão do pool, roda o SELECT e a devolve: a mesma
        // ida ao banco que uma requisição faria.
        await using NpgsqlCommand command = dataSource.CreateCommand(Sql);
        await command.ExecuteScalarAsync(cancellationToken);

        HealthCheckResult healthy = HealthCheckResult.Healthy();

        return healthy;
    }

    /// <summary>
    ///     Abre uma <see cref="Activity"/> marcada como "não gravar", que
    ///     vira o pai das idas ao banco desta checagem.
    /// </summary>
    /// <remarks>
    ///     Por quê: a checagem roda a cada poucos segundos. Os spans do
    ///     Npgsql dela (o <c>SELECT 1</c> e, quando o pool abre uma conexão
    ///     nova, o <c>CONNECT</c>) virariam traces sozinhos no APM; com o
    ///     banco fora, cada <c>CONNECT</c> que falha viraria ainda um erro
    ///     do APM, a mesma falha registrada a cada 10 s.
    ///     Como funciona: o sampler padrão do OpenTelemetry segue o pai. Se
    ///     o pai não é gravado (a flag Recorded desligada, o padrão de uma
    ///     Activity criada com <c>new</c>), os filhos também não são. É a
    ///     mesma regra que tira dos traces o SELECT feito dentro de uma
    ///     requisição ao <c>/health</c>, que o OpenTelemetrySetup da API já
    ///     descarta.
    ///     Por que não um filtro do Npgsql: o filtro de comando não pega o
    ///     <c>CONNECT</c>, e o do <c>CONNECT</c> só liga ou desliga todos,
    ///     inclusive os das requisições, que mostram no APM o custo de
    ///     abrir uma conexão.
    ///     O <c>using</c> para a Activity no fim da checagem, e a Activity
    ///     anterior volta a ser a atual.
    /// </remarks>
    private static Activity StartUntracedScope()
    {
        Activity scope = new("DatabaseHealthCheck")
        {
            ActivityTraceFlags = ActivityTraceFlags.None
        };

        Activity started = scope.Start();

        return started;
    }
}
