using ResilientOrders.Domain.Common.Results;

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
///         O Pagamento fora do ar é uma falha <b>esperada</b> (passo 2): volta
///         como <c>Payment.Unavailable</c> dentro do resultado, e não como
///         exceção. A demora continua sem proteção: o handler espera junto,
///         até o timeout do <see cref="HttpClient"/> (passo 5).
///     </para>
/// </remarks>
public interface IPaymentGateway
{
    /// <summary>
    ///     Pede ao Pagamento a autorização da cobrança.
    /// </summary>
    /// <param name="orderId">O pedido que está sendo pago.</param>
    /// <param name="amount">O valor a cobrar: o total do pedido.</param>
    /// <param name="cancellationToken">
    ///     Cancela a espera pela resposta (o cliente desistiu da requisição,
    ///     por exemplo).
    /// </param>
    /// <returns>
    ///     Sucesso quando a cobrança é aprovada; <c>Payment.Unavailable</c>
    ///     quando o Pagamento não pôde ser alcançado, respondeu com erro de
    ///     servidor (5xx) ou demorou mais que o timeout.
    /// </returns>
    /// <exception cref="HttpRequestException">
    ///     O Pagamento recusou a requisição (4xx): um bug de quem chama, não
    ///     uma indisponibilidade.
    /// </exception>
    Task<Result<Success>> AuthorizeAsync(
        Guid orderId,
        decimal amount,
        CancellationToken cancellationToken);
}
