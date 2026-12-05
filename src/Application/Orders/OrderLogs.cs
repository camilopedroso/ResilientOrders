using Microsoft.Extensions.Logging;

namespace ResilientOrders.Application.Orders;

/// <summary>
///     Os fatos de negócio dos pedidos, logados pelos handlers e definidos com
///     o source generator <c>[LoggerMessage]</c>.
/// </summary>
/// <remarks>
///     <para>
///         Por quê: os painéis do Kibana (valor por hora, top 10 clientes,
///         pedidos presos em <c>Pending</c>) somam e agrupam campos. Por isso
///         cada valor vai num campo próprio (<c>CustomerId</c>,
///         <c>Total</c>...), nunca só dentro de um JSON, que o Elastic
///         guardaria como texto.
///     </para>
///     <para>
///         Para que serve o <c>EventName</c>: é o "prefixo" que diz em que
///         ponto do fluxo a entrada foi escrita. Fixo, ele é o filtro do
///         painel e o nome que a busca no código acha.
///     </para>
///     <para>
///         Quando: o fato é logado depois do commit que o grava. Logado antes,
///         um painel de valor por hora somaria também os pedidos que nunca
///         chegaram ao banco.
///     </para>
///     <para>
///         Quem: todo evento leva o <c>CustomerId</c>, para o time saber quem
///         fez cada operação. Nada além do id: nome, documento e cartão nunca
///         entram no log.
///     </para>
///     <para>
///         Os <c>EventId</c> dos pedidos ficam na faixa 1000.
///     </para>
/// </remarks>
internal static partial class OrderLogs
{
    /// <summary>
    ///     Um pedido novo, já gravado como <c>Pending</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         O <c>ItemCount</c> é a soma das quantidades: 2x A e 1x B são 3
    ///         itens, não 2.
    ///     </para>
    ///     <para>
    ///         O <c>Status</c> vem também aqui, e não só no
    ///         <see cref="OrderStatusChanged"/>: com os dois eventos trazendo
    ///         <c>OrderId</c> e <c>Status</c>, o último de cada pedido diz em
    ///         que estado ele está (o painel dos presos em <c>Pending</c>).
    ///     </para>
    /// </remarks>
    [LoggerMessage(
        EventId = 1001,
        EventName = "OrderPlaced",
        Level = LogLevel.Information,
        Message = "Cliente {CustomerId} fez o pedido {OrderId} de {Total} "
            + "com {ItemCount} itens, em {Status}")]
    public static partial void OrderPlaced(
        this ILogger logger,
        Guid customerId,
        Guid orderId,
        decimal total,
        int itemCount,
        string status);

    /// <summary>
    ///     O pedido mudou de status (hoje, de <c>Pending</c> para
    ///     <c>Paid</c>), já gravado.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         O <c>PreviousStatus</c> é o "de" e o <c>Status</c>, o "para".
    ///         O "para" fica com o mesmo nome do <see cref="OrderPlaced"/>:
    ///         o último <c>Status</c> de cada pedido, venha de qual evento
    ///         vier, diz em que estado ele está. Com os dois, um painel conta
    ///         as transições (quantos pagos foram cancelados, na saga).
    ///     </para>
    ///     <para>
    ///         O <c>Total</c> vem junto para o painel do valor pago: o Elastic
    ///         não junta entradas, então a soma só sai se o valor estiver na
    ///         própria entrada do pagamento.
    ///     </para>
    /// </remarks>
    [LoggerMessage(
        EventId = 1002,
        EventName = "OrderStatusChanged",
        Level = LogLevel.Information,
        Message = "Pedido {OrderId} do cliente {CustomerId} passou de "
            + "{PreviousStatus} a {Status}, com {Total}")]
    public static partial void OrderStatusChanged(
        this ILogger logger,
        Guid orderId,
        Guid customerId,
        string previousStatus,
        string status,
        decimal total);
}
