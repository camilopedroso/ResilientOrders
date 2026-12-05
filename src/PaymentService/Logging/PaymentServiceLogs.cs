using ResilientOrders.PaymentService.Simulation;

namespace ResilientOrders.PaymentService.Logging;

/// <summary>
///     Os logs do Pagamento simulado, definidos com o source generator
///     <c>[LoggerMessage]</c>, como os do Pedidos.
/// </summary>
/// <remarks>
///     <para>
///         Por quê: o <c>EventName</c> é o "prefixo" que diz em que ponto do
///         fluxo a entrada foi escrita. Sem ele, a autorização era a única
///         entrada de um pedido sem <c>event_name</c> no Kibana.
///     </para>
///     <para>
///         Os <c>EventId</c> do Pagamento simulado ficam na faixa 3000. A 2000
///         é das chamadas que o Pedidos faz ao Pagamento
///         (<c>PaymentLogs</c>, na Infrastructure do Pedidos).
///     </para>
/// </remarks>
internal static partial class PaymentServiceLogs
{
    /// <summary>
    ///     O destino de uma autorização: aprovada, falha simulada ou
    ///     indisponível.
    /// </summary>
    [LoggerMessage(
        EventId = 3001,
        EventName = "PaymentAuthorizationCompleted",
        Level = LogLevel.Information,
        Message = "Autorização do pedido {OrderId} ({Amount}): {Outcome}")]
    public static partial void PaymentAuthorizationCompleted(
        this ILogger logger,
        Guid orderId,
        decimal amount,
        SimulatedOutcome outcome);

    /// <summary>
    ///     O comportamento da simulação mudou (<c>PUT /api/simulation</c>).
    /// </summary>
    /// <remarks>
    ///     Para que serve: no Kibana, explica por que as autorizações
    ///     seguintes ficaram lentas ou passaram a falhar.
    /// </remarks>
    [LoggerMessage(
        EventId = 3002,
        EventName = "SimulationChanged",
        Level = LogLevel.Information,
        Message = "Simulação alterada: latência {LatencyMs} ms, "
            + "taxa de erro {ErrorRate}, indisponível {IsUnavailable}")]
    public static partial void SimulationChanged(
        this ILogger logger,
        int latencyMs,
        double errorRate,
        bool isUnavailable);
}
