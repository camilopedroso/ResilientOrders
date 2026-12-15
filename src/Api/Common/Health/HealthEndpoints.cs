using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpLogging;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using InfrastructureRegistration =
    ResilientOrders.Infrastructure.DependencyInjection;

namespace ResilientOrders.Api.Common.Health;

/// <summary>
///     Os dois endpoints de saúde da API: <c>/health/live</c> e
///     <c>/health/ready</c>.
/// </summary>
/// <remarks>
///     <para>
///         Por quê dois: cada um responde a uma pergunta diferente de quem
///         cuida das instâncias (o compose, um load balancer, o Kubernetes).
///         O live pergunta "o processo está vivo, ou é melhor reiniciá-lo?".
///         O ready pergunta "posso mandar tráfego para esta instância?".
///     </para>
///     <para>
///         Resposta: 200 com o texto <c>Healthy</c>, ou 503 com
///         <c>Unhealthy</c> (o formato padrão do ASP.NET Core).
///     </para>
/// </remarks>
internal static class HealthEndpoints
{
    /// <summary>
    ///     O prefixo dos dois endpoints. O <c>OpenTelemetrySetup</c> o usa
    ///     para deixar essas requisições fora dos traces.
    /// </summary>
    public const string PathPrefix = "/health";

    // De quanto em quanto tempo o .NET roda as checagens em segundo plano
    // para o HealthStatusChangePublisher. A hora da queda no log fica
    // precisa em até este intervalo; o custo é um SELECT 1 a cada 10 s.
    private static readonly TimeSpan PublishPeriod = TimeSpan.FromSeconds(10);

    /// <summary>
    ///     Registra o <see cref="HealthStatusChangePublisher"/>, que loga
    ///     quando a instância fica unhealthy e quando volta.
    /// </summary>
    public static IServiceCollection AddHealthStatusLogging(
        this IServiceCollection services)
    {
        services.AddSingleton<IHealthCheckPublisher,
                              HealthStatusChangePublisher>();

        services.Configure<HealthCheckPublisherOptions>(options =>
        {
            options.Period = PublishPeriod;
            // As mesmas checagens do /health/ready: "unhealthy" no log
            // quer dizer o mesmo que o 503 do endpoint.
            options.Predicate = IsReadinessCheck;
        });

        return services;
    }

    public static IEndpointRouteBuilder MapHealthEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        // O live não consulta nada: se a API consegue responder, o processo
        // está vivo. Por quê: com o banco aqui, uma queda do banco faria o
        // orquestrador reiniciar todas as instâncias, sem consertar nada.
        HealthCheckOptions liveOptions = new()
        {
            Predicate = _ => false
        };

        // O ready roda só as checagens com a tag de prontidão (hoje, o
        // banco; ver o AddInfrastructure).
        HealthCheckOptions readyOptions = new()
        {
            Predicate = IsReadinessCheck
        };

        // Fora do HTTP logging (nenhum campo logado, e o middleware deixa a
        // requisição passar sem log): a checagem chega a cada poucos
        // segundos, e cada uma viraria uma entrada no log.
        endpoints.MapHealthChecks($"{PathPrefix}/live", liveOptions)
                 .WithHttpLogging(HttpLoggingFields.None);
        endpoints.MapHealthChecks($"{PathPrefix}/ready", readyOptions)
                 .WithHttpLogging(HttpLoggingFields.None);

        return endpoints;
    }

    private static bool IsReadinessCheck(HealthCheckRegistration check) =>
        check.Tags.Contains(InfrastructureRegistration.ReadinessTag);
}
