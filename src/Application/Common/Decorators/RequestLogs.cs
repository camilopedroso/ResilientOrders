using Microsoft.Extensions.Logging;

namespace ResilientOrders.Application.Common.Decorators;

/// <summary>
///     Os logs do <see cref="LoggingDecorator{TRequest, TResult}"/>, um por
///     request (command ou query), definidos com o source generator
///     <c>[LoggerMessage]</c>.
/// </summary>
/// <remarks>
///     <para>
///         Por quê: o <c>EventName</c> é o "prefixo" que diz em que ponto do
///         fluxo a entrada foi escrita. Sucesso e falha têm nomes próprios,
///         então o filtro do painel (latência por caso de uso, taxa de erro)
///         separa os dois pelo <c>event_name</c>, como nos outros eventos.
///     </para>
///     <para>
///         Os <c>EventId</c> dos requests ficam na faixa 100: valem para
///         todos os casos de uso, antes das faixas de cada área (1000 para
///         os pedidos, 2000 para as chamadas ao Pagamento).
///     </para>
/// </remarks>
internal static partial class RequestLogs
{
    /// <summary>
    ///     O request terminou com sucesso.
    /// </summary>
    [LoggerMessage(
        EventId = 101,
        EventName = "RequestCompleted",
        Level = LogLevel.Information,
        Message = "{RequestName} concluído em {ElapsedMs:0.0} ms")]
    public static partial void RequestCompleted(
        this ILogger logger,
        string requestName,
        double elapsedMs);

    /// <summary>
    ///     O request terminou com uma falha esperada (validação, não
    ///     encontrado, Pagamento fora do ar).
    /// </summary>
    /// <remarks>
    ///     Warning, não Error: a API respondeu corretamente com um 4xx ou um
    ///     503. É o único log da falha (um log por falha): o motivo técnico,
    ///     quando há, fica no trace.
    /// </remarks>
    [LoggerMessage(
        EventId = 102,
        EventName = "RequestFailed",
        Level = LogLevel.Warning,
        Message = "{RequestName} falhou em {ElapsedMs:0.0} ms com "
            + "{ErrorCodes}")]
    public static partial void RequestFailed(
        this ILogger logger,
        string requestName,
        double elapsedMs,
        string[] errorCodes);
}
