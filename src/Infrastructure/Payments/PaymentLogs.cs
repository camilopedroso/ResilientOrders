using Microsoft.Extensions.Logging;

namespace ResilientOrders.Infrastructure.Payments;

/// <summary>
///     Os logs das chamadas ao Pagamento, definidos com o source generator
///     <c>[LoggerMessage]</c>.
/// </summary>
/// <remarks>
///     <para>
///         Por quê: o <c>EventName</c> é o "prefixo" que diz em que ponto do
///         fluxo a entrada foi escrita. Ele é fixo e vira um campo do log, o
///         mesmo nome que o filtro do painel usa e que a busca no código
///         acha.
///     </para>
///     <para>
///         Para que serve: o código gerado confere se o nível está ligado
///         antes de montar a mensagem, e quem loga escreve uma linha só
///         (<c>logger.PaymentCallCompleted(...)</c>).
///     </para>
///     <para>
///         Os <c>EventId</c> do Pagamento ficam na faixa 2000.
///     </para>
/// </remarks>
internal static partial class PaymentLogs
{
    /// <summary>
    ///     Uma chamada ao Pagamento que teve resposta, qualquer que seja o
    ///     status: o que o Pedidos enviou e o que o Pagamento respondeu.
    /// </summary>
    [LoggerMessage(
        EventId = 2001,
        EventName = "PaymentCallCompleted",
        Level = LogLevel.Information,
        Message = "Pagamento respondeu {StatusCode} em {ElapsedMs:0.0} ms "
            + "a {Method} {Uri}. Request: {RequestBody}. "
            + "Resposta: {ResponseBody}")]
    public static partial void PaymentCallCompleted(
        this ILogger logger,
        int statusCode,
        double elapsedMs,
        string method,
        Uri? uri,
        string? requestBody,
        string? responseBody);
}
