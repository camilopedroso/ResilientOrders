using System.Reflection;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace ResilientOrders.Api.Common.Observability;

/// <summary>
///     Liga o OpenTelemetry na API: traces, logs e métricas saem por OTLP
///     para o coletor (o <c>edot-collector</c> do compose), que os grava no
///     Elasticsearch.
/// </summary>
/// <remarks>
///     <para>
///         Por quê: o log diz o que aconteceu; o trace diz onde o tempo foi
///         gasto e qual chamada falhou. Com os dois no Elastic, ligados pelo
///         mesmo <c>trace_id</c>, uma requisição lenta ou com erro se explica
///         numa tela só.
///     </para>
///     <para>
///         Quando: só com o endereço do coletor configurado
///         (<c>OTEL_EXPORTER_OTLP_ENDPOINT</c>, a variável padrão do
///         OpenTelemetry). No compose ela vem do <c>compose.yaml</c>; com
///         <c>dotnet run</c>, do <c>launchSettings.json</c>. Nos testes ela
///         não existe, e nada é ligado.
///     </para>
/// </remarks>
internal static class OpenTelemetrySetup
{
    // O nome do serviço no Kibana (campo service.name): é por ele que se
    // separam a API e o Pagamento nos traces e nos logs.
    private const string ServiceName = "resilient-orders-api";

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
            .WithTracing(ConfigureTracing)
            .WithLogging(
                configureBuilder: null,
                configureOptions: options =>
                    // Por quê: sem isto, o corpo do log no Elastic seria o
                    // modelo da mensagem ("Cliente {CustomerId} fez o
                    // pedido {OrderId}..."), e não o texto com os valores.
                    // Os valores continuam também em campos próprios
                    // (attributes.OrderId, attributes.Total...), que são
                    // os que os painéis usam.
                    options.IncludeFormattedMessage = true)
            // As métricas do runtime do .NET: tempo de CPU do processo
            // (dotnet.process.cpu.time), memória (working set), coletas e
            // heap do GC, threads do pool.
            // Por quê: para ver o consumo de CPU e memória de cada serviço
            // e de cada instância, e cruzá-lo com a latência e o volume.
            // Como: desde o .NET 9 o próprio runtime publica essas métricas
            // pelo meter "System.Runtime"; basta escutá-lo, sem pacote de
            // instrumentação (como a fonte "System.Net.Http" nos traces).
            // Onde é usado: no painel técnico do Kibana (passo 3.7). A
            // tabela de instâncias do APM continua sem CPU e memória: ela
            // lê métricas do host (system.cpu.utilization), que o SDK do
            // .NET não gera.
            // Exportadas a cada 60 segundos (o padrão do OpenTelemetry).
            .WithMetrics(metrics => metrics.AddMeter("System.Runtime"))
            // Um exportador só, para traces, logs e métricas. O endereço e
            // o protocolo (gRPC, porta 4317) vêm das variáveis
            // OTEL_EXPORTER_OTLP_*.
            .UseOtlpExporter();

        return builder;
    }

    private static void ConfigureTracing(TracerProviderBuilder tracing)
    {
        tracing
            // Um span para cada requisição que chega, com a rota
            // (POST api/orders), o status code e a exceção, se houver.
            .AddAspNetCoreInstrumentation()
            // Um span para cada chamada que sai pelo HttpClient (hoje, só
            // ao Pagamento). Desde o .NET 9, o próprio HttpClient cria esses
            // spans pela fonte "System.Net.Http"; basta escutá-la, sem
            // pacote de instrumentação.
            // Para que serve: quando o Pagamento falha, o motivo fica no
            // atributo error.type do span (conexão recusada, timeout, 503).
            // O PaymentGateway não loga o motivo de propósito: a falha já
            // tem um log, o Warning do LoggingDecorator, e um segundo log
            // seria a mesma falha duas vezes.
            .AddSource("System.Net.Http")
            // Um span para cada ida ao PostgreSQL, criado pelo próprio Npgsql
            // pela fonte "Npgsql"; basta escutá-la, como a do HttpClient.
            // Por quê: a duração do banco fica só no trace, sem log
            // (decisão do passo 3.6). Um log por chamada ao banco seria
            // ruído na análise dos logs.
            // Para que serve: no trace de uma requisição, cada batch do
            // UnitOfWork (o pedido gravado como Pending, depois o update
            // para Paid) e cada leitura do OrderQueries aparecem com a sua
            // duração. O SQL vai no span com os marcadores ($1, $2), nunca
            // com os valores.
            // Onde é usado: no APM do Kibana, no trace da requisição (os
            // spans ficam em traces-*, fora do data view ResilientOrders).
            // O pacote Npgsql.OpenTelemetry não é preciso: o AddNpgsql()
            // dele só faz este mesmo AddSource("Npgsql").
            .AddSource("Npgsql");
    }

    /// <summary>
    ///     A versão do assembly com o hash do commit, por exemplo
    ///     <c>1.0.0+729313a7...</c>: o SDK do .NET acrescenta o hash sozinho
    ///     ao compilar dentro de um repositório git.
    /// </summary>
    /// <remarks>
    ///     Por quê: com a versão em cada trace, um aumento de latência no
    ///     Kibana aponta para o commit que entrou no ar.
    ///     Onde é usado: no atributo service.version de todo trace e log.
    ///     No Docker, o hash só existe porque o Dockerfile copia a pasta
    ///     .git para o estágio de build.
    /// </remarks>
    private static string ReadServiceVersion()
    {
        Assembly assembly = typeof(OpenTelemetrySetup).Assembly;
        string? version = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        return version ?? "unknown";
    }
}
