using System.Reflection;
using OpenTelemetry;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace ResilientOrders.PaymentService.Observability;

/// <summary>
///     Liga o OpenTelemetry no Pagamento: traces e logs saem por OTLP para o
///     coletor, como na API.
/// </summary>
/// <remarks>
///     <para>
///         Por quê: a chamada do Pedidos ao Pagamento vira um trace só, com
///         os spans dos dois serviços. O HttpClient do Pedidos manda o
///         contexto no header <c>traceparent</c>, e o ASP.NET Core daqui o
///         continua.
///     </para>
///     <para>
///         Por que uma cópia, e não um projeto compartilhado com a API: os
///         dois serviços só conversam por HTTP, como dois microsserviços de
///         verdade, e a configuração do Pagamento é menor (ele não chama
///         ninguém).
///     </para>
///     <para>
///         Quando: só com <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> configurado
///         (no <c>compose.yaml</c> ou no <c>launchSettings.json</c>). Nos
///         testes, nada é ligado.
///     </para>
/// </remarks>
internal static class OpenTelemetrySetup
{
    // O nome do serviço no Kibana (campo service.name).
    private const string ServiceName = "resilient-orders-payment";

    private const string EndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    public static IHostApplicationBuilder AddObservability(
        this IHostApplicationBuilder builder)
    {
        string? endpoint = builder.Configuration[EndpointKey];
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return builder;
        }

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(
                ServiceName,
                serviceVersion: ReadServiceVersion()))
            // Um span para cada requisição que chega, menos as do
            // /health/live, que viraria um trace a cada checagem.
            .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation(
                options => options.Filter = IsTraced))
            .WithLogging(
                configureBuilder: null,
                // O texto com os valores no corpo do log, não o modelo.
                configureOptions: options =>
                    options.IncludeFormattedMessage = true)
            .UseOtlpExporter();

        return builder;
    }

    private static bool IsTraced(HttpContext context) =>
        context.Request.Path != HealthPaths.Live;

    // A versão calculada pelo MinVer a partir das tags do git (1.1.0), no
    // service.version. Detalhes no OpenTelemetrySetup da API.
    private static string ReadServiceVersion()
    {
        Assembly assembly = typeof(OpenTelemetrySetup).Assembly;
        string? version = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        return version ?? "unknown";
    }
}
