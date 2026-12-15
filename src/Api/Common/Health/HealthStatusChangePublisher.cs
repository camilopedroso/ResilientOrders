using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ResilientOrders.Api.Common.Health;

/// <summary>
///     Loga quando a saúde da instância muda: um Error quando ela fica
///     unhealthy, um Information quando ela volta. Enquanto nada muda, não
///     loga nada.
/// </summary>
/// <remarks>
///     <para>
///         Por quê: a checagem roda a cada 10 s. Um log por checagem seria
///         a mesma falha logada centenas de vezes num incidente de uma
///         hora; nenhum log deixaria o incidente sem registro. A mudança de
///         estado é o que interessa: quando caiu e quando voltou.
///     </para>
///     <para>
///         Como funciona: o .NET tem um serviço em segundo plano que roda
///         as checagens de tempos em tempos (o intervalo está no
///         <see cref="HealthEndpoints"/>) e entrega o resultado a cada
///         <see cref="IHealthCheckPublisher"/> registrado. Ele roda sempre,
///         mesmo sem ninguém chamando o <c>/health</c> (com
///         <c>dotnet run</c>, por exemplo).
///     </para>
///     <para>
///         Estado: o último status fica guardado neste objeto, que é
///         singleton. O serviço chama o <see cref="PublishAsync"/> de um
///         ciclo por vez, nunca dois ao mesmo tempo, então não há disputa
///         entre threads.
///     </para>
/// </remarks>
internal sealed class HealthStatusChangePublisher(
    ILogger<HealthStatusChangePublisher> logger,
    TimeProvider clock)
    : IHealthCheckPublisher
{
    // Começa saudável: a API só sobe com o banco no ar (o
    // MigrateDatabaseAsync do Program.cs falha antes). Assim, subir
    // saudável não gera log, e a primeira queda gera.
    private HealthStatus _lastStatus = HealthStatus.Healthy;

    // Quando a checagem viu a queda; usado para contar quanto tempo a
    // instância ficou fora.
    private DateTimeOffset _unhealthySince;

    public Task PublishAsync(
        HealthReport report,
        CancellationToken cancellationToken)
    {
        HealthStatus previous = _lastStatus;
        HealthStatus current = report.Status;

        if (current == previous)
        {
            return Task.CompletedTask;
        }

        _lastStatus = current;

        // Hoje só existem Healthy e Unhealthy (nenhuma checagem devolve
        // Degraded); qualquer coisa diferente de Healthy conta como queda.
        if (current == HealthStatus.Healthy)
        {
            LogRecovery(previous, current);
        }
        else if (previous == HealthStatus.Healthy)
        {
            LogFailure(report, previous, current);
        }

        return Task.CompletedTask;
    }

    private void LogFailure(
        HealthReport report,
        HealthStatus previous,
        HealthStatus current)
    {
        _unhealthySince = clock.GetUtcNow();

        List<KeyValuePair<string, HealthReportEntry>> failed =
        [
            .. report.Entries.Where(
                entry => entry.Value.Status != HealthStatus.Healthy)
        ];

        string failedChecks = string.Join(", ", failed.Select(e => e.Key));

        // O motivo da primeira checagem que falhou: a mensagem da exceção
        // (conexão recusada, senha errada) ou, sem exceção, a descrição.
        HealthReportEntry first = failed[0].Value;
        string reason = first.Exception?.Message
            ?? first.Description
            ?? "sem descrição";

        logger.InstanceBecameUnhealthy(
            first.Exception,
            current.ToString(),
            previous.ToString(),
            failedChecks,
            reason);
    }

    private void LogRecovery(HealthStatus previous, HealthStatus current)
    {
        DateTimeOffset now = clock.GetUtcNow();
        TimeSpan downFor = now - _unhealthySince;
        double downForSeconds = Math.Round(downFor.TotalSeconds, 1);

        logger.InstanceRecovered(
            current.ToString(),
            previous.ToString(),
            downForSeconds);
    }
}
