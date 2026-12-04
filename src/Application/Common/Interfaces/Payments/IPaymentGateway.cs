namespace ResilientOrders.Application.Common.Interfaces.Payments;

/// <summary>
///     O serviço de Pagamento, visto pelo Pedidos: autoriza a cobrança do total
///     de um pedido.
/// </summary>
/// <remarks>
///     <para>
///         A Application só conhece esta interface; quem fala HTTP é a
///         implementação na Infrastructure. Assim o handler não sabe (nem
///         precisa saber) que o Pagamento é um serviço remoto, e os testes da
///         Application trocam a chamada por um mock.
///     </para>
///     <para>
///         Por enquanto, <b>sem nenhuma proteção</b>, de propósito (passo 1):
///         qualquer falha do Pagamento (erro, indisponibilidade, demora) chega
///         ao handler como exceção ou como espera. Cada passo seguinte da série
///         trata uma parte disso.
///     </para>
/// </remarks>
public interface IPaymentGateway
{
    /// <summary>
    ///     Pede ao Pagamento a autorização da cobrança. Termina sem erro quando
    ///     ela é aprovada.
    /// </summary>
    /// <param name="orderId">O pedido que está sendo pago.</param>
    /// <param name="amount">O valor a cobrar: o total do pedido.</param>
    /// <param name="cancellationToken">
    ///     Cancela a espera pela resposta (o cliente desistiu da requisição,
    ///     por exemplo).
    /// </param>
    /// <exception cref="HttpRequestException">
    ///     O Pagamento respondeu com erro ou não pôde ser alcançado.
    /// </exception>
    Task AuthorizeAsync(
        Guid orderId,
        decimal amount,
        CancellationToken cancellationToken);
}
