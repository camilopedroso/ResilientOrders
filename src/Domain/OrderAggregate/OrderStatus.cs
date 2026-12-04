namespace ResilientOrders.Domain.OrderAggregate;

/// <summary>Em que ponto do ciclo de vida o pedido está.</summary>
/// <remarks>
///     Gravado no banco pelo nome (<c>'Pending'</c>, <c>'Paid'</c>), não pelo
///     número: a linha fica legível numa consulta, e reordenar os valores daqui
///     não muda o significado do que já está gravado. Renomear um valor, por
///     outro lado, exige um script que atualize as linhas existentes. O
///     cancelamento entra com a saga (passo 11).
/// </remarks>
public enum OrderStatus
{
    /// <summary>Registrado, esperando a autorização do pagamento.</summary>
    Pending,

    /// <summary>O Pagamento autorizou a cobrança.</summary>
    Paid
}
