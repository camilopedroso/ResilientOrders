namespace ResilientOrders.Api.Common.Errors;

/// <summary>
///     Os logs dos desfechos que a borda da API trata sozinha (a exceção que
///     ninguém previu e o cliente que desistiu), definidos com o source
///     generator <c>[LoggerMessage]</c>.
/// </summary>
/// <remarks>
///     <para>
///         Por quê: o <c>EventName</c> é o "prefixo" que diz em que ponto do
///         fluxo a entrada foi escrita, como nos outros logs. Com ele, o
///         filtro do painel acha as falhas inesperadas e os cancelamentos sem
///         depender do texto da mensagem.
///     </para>
///     <para>
///         Os <c>EventId</c> da borda da API ficam na faixa 10, antes da
///         faixa 100 dos requests (<c>RequestLogs</c>, na Application).
///     </para>
/// </remarks>
internal static partial class ErrorLogs
{
    /// <summary>
    ///     Uma exceção que escapou de um controller e virou 500.
    /// </summary>
    /// <remarks>
    ///     Error, e não Warning: ao contrário dos 4xx, que são falhas
    ///     esperadas, isto é algo que alguém precisa olhar. A exceção vai
    ///     junto, com o stack trace: é o único log dela.
    /// </remarks>
    [LoggerMessage(
        EventId = 11,
        EventName = "UnhandledException",
        Level = LogLevel.Error,
        Message = "Exceção não tratada em {Method} {Path}")]
    public static partial void UnhandledException(
        this ILogger logger,
        Exception exception,
        string method,
        string path);

    /// <summary>
    ///     O cliente desistiu da requisição, que virou 499.
    /// </summary>
    /// <remarks>
    ///     Information: não é um erro da API, e não deve aparecer junto dos
    ///     500.
    /// </remarks>
    [LoggerMessage(
        EventId = 12,
        EventName = "RequestCancelledByClient",
        Level = LogLevel.Information,
        Message = "Requisição cancelada pelo cliente em {Method} {Path}")]
    public static partial void RequestCancelledByClient(
        this ILogger logger,
        string method,
        string path);
}
