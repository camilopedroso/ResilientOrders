namespace ResilientOrders.Api.Common.Health;

/// <summary>
///     Os logs das mudanças de saúde da instância, definidos com o source
///     generator <c>[LoggerMessage]</c>. Escritos só pelo
///     <see cref="HealthStatusChangePublisher"/>.
/// </summary>
/// <remarks>
///     <para>
///         Por quê: os endpoints <c>/health</c> ficam fora dos logs, porque
///         são chamados a cada poucos segundos. Sem estes dois eventos, não
///         ficaria registrado que, no dia A, hora B, a instância ficou
///         unhealthy, nem quando ela voltou.
///     </para>
///     <para>
///         Os <c>EventId</c> ficam na faixa 20, ao lado da faixa 10 da
///         <c>ErrorLogs</c>: os dois são da borda da API.
///     </para>
/// </remarks>
internal static partial class HealthLogs
{
    /// <summary>
    ///     A instância deixou de estar saudável: o começo do incidente.
    /// </summary>
    /// <remarks>
    ///     Error: sem o banco, a instância não atende ninguém, e alguém
    ///     precisa olhar. A exceção da checagem vai junto, com o stack trace:
    ///     é o único log dela (o do próprio .NET está desligado no
    ///     <c>appsettings.json</c>).
    /// </remarks>
    [LoggerMessage(
        EventId = 21,
        EventName = "InstanceBecameUnhealthy",
        Level = LogLevel.Error,
        Message = "A instância passou de {PreviousStatus} para {Status}: "
            + "falhou {FailedChecks} ({Reason})")]
    public static partial void InstanceBecameUnhealthy(
        this ILogger logger,
        Exception? exception,
        string status,
        string previousStatus,
        string failedChecks,
        string reason);

    /// <summary>
    ///     A instância voltou a estar saudável: o fim do incidente, com
    ///     quanto tempo ele durou.
    /// </summary>
    /// <remarks>
    ///     Information: é uma boa notícia. A duração é contada a partir da
    ///     checagem que viu a queda, então tem a precisão do intervalo entre
    ///     as checagens (10 s).
    /// </remarks>
    [LoggerMessage(
        EventId = 22,
        EventName = "InstanceRecovered",
        Level = LogLevel.Information,
        Message = "A instância passou de {PreviousStatus} para {Status} "
            + "depois de {DownForSeconds} s")]
    public static partial void InstanceRecovered(
        this ILogger logger,
        string status,
        string previousStatus,
        double downForSeconds);
}
