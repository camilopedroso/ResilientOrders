using System.Net.Http.Json;
using ResilientOrders.Application.Common.Interfaces.Payments;
using ResilientOrders.Domain.Common.DomainErrors;
using ResilientOrders.Domain.Common.Results;

namespace ResilientOrders.Infrastructure.Payments;

/// <summary>
///     Chama o Pagamento por HTTP (<c>POST /api/payments</c>). Um typed client:
///     o <see cref="HttpClient"/> vem do <c>IHttpClientFactory</c>, já com o
///     endereço base configurado em
///     <see cref="DependencyInjection.AddInfrastructure"/>.
/// </summary>
/// <remarks>
///     <para>
///         <b>Falha controlada (passo 2):</b> o Pagamento fora do ar, um 5xx ou
///         o timeout do <see cref="HttpClient"/> viram
///         <c>Payment.Unavailable</c>, que a API responde como 503. Um 4xx
///         continua sendo exceção: é o Pedidos mandando algo errado, um bug, e
///         não o Pagamento indisponível.
///     </para>
///     <para>
///         O que ainda falta aqui, e o passo que traz cada coisa:
///     </para>
///     <list type="bullet">
///         <item>
///             <b>Timeout:</b> vale o padrão do <see cref="HttpClient"/>,
///             <b>100 segundos</b>. Com o Pagamento lento, cada pedido fica
///             preso esse tempo todo, segurando uma conexão e uma thread (passo
///             5).
///         </item>
///         <item><b>Retry:</b> uma falha passageira (um 503 isolado) derruba o
///         pedido na hora (passo 6).</item>
///         <item>
///             <b>Circuit breaker:</b> com o Pagamento fora do ar, toda
///             requisição continua tentando e esperando, mesmo que a resposta
///             seja sempre a mesma (passo 7).
///         </item>
///     </list>
///     <para>
///         Por que o <c>IHttpClientFactory</c>, e não um <c>new
///         HttpClient()</c>: ele reaproveita as conexões entre as requisições
///         (criar um cliente por chamada esgota as portas da máquina sob carga)
///         e é onde o pipeline de resiliência do
///         <c>Microsoft.Extensions.Http.Resilience</c> vai se encaixar no passo
///         6.
///     </para>
/// </remarks>
internal sealed class PaymentGateway(HttpClient httpClient) : IPaymentGateway
{
    // Relativo: o HttpClient junta com o endereço base (BaseAddress) do
    // Pagamento.
    private const string AuthorizePath = "api/payments";

    public async Task<Result<Success>> AuthorizeAsync(
        Guid orderId,
        decimal amount,
        CancellationToken cancellationToken)
    {
        // O contrato é do Pagamento; este record é a cópia do Pedidos. Os dois
        // serviços não dividem código: só o formato do JSON precisa bater.
        AuthorizePaymentRequest request = new(orderId, amount);

        // null quando o Pagamento nem respondeu (rede ou timeout).
        using HttpResponseMessage? response =
            await TrySendAsync(request, cancellationToken);

        if (response is null)
        {
            return Errors.Payments.Unavailable;
        }

        // 500, 502, 503, 504...: o Pagamento respondeu, mas não conseguiu
        // atender. A requisição estava certa e pode dar certo mais tarde.
        bool isServerError = (int)response.StatusCode >= 500;

        if (isServerError)
        {
            return Errors.Payments.Unavailable;
        }

        // Um 4xx sobra para cá e continua virando HttpRequestException: um
        // 503 para o cliente diria "tente mais tarde", e tentar de novo não
        // conserta um bug. O corpo da resposta (o paymentId) não é lido: o
        // pedido ainda não guarda o pagamento.
        response.EnsureSuccessStatusCode();

        return Result.Success;
    }

    /// <summary>
    ///     Envia a autorização e devolve a resposta, ou <see langword="null"/>
    ///     quando o Pagamento não respondeu.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Só a ida pela rede fica dentro do <c>try</c>. O
    ///         <c>EnsureSuccessStatusCode</c> lança o mesmo
    ///         <see cref="HttpRequestException"/>, e o 4xx que ele denuncia
    ///         não pode ser confundido com o Pagamento fora do ar.
    ///     </para>
    ///     <para>
    ///         Por que os <c>catch</c> não logam: uma falha, um log. O log
    ///         desta é o Warning do <c>LoggingDecorator</c>, com
    ///         <c>Payment.Unavailable</c>. O motivo (conexão recusada, DNS,
    ///         timeout) não se perde: o próprio <see cref="HttpClient"/>
    ///         (.NET 9+) o grava no atributo <c>error.type</c> do span da
    ///         chamada, no mesmo trace do Warning.
    ///     </para>
    /// </remarks>
    private async Task<HttpResponseMessage?> TrySendAsync(
        AuthorizePaymentRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            HttpResponseMessage response = await httpClient.PostAsJsonAsync(
                AuthorizePath,
                request,
                cancellationToken);

            return response;
        }
        catch (HttpRequestException)
        {
            // Sem resposta nenhuma: conexão recusada, nome que não resolve,
            // conexão derrubada no meio.
            return null;
        }
        catch (TaskCanceledException)
            when (!cancellationToken.IsCancellationRequested)
        {
            // Por quê: o timeout do HttpClient (100 s por padrão) chega como
            // TaskCanceledException, a mesma exceção do cancelamento.
            // Como separar: se o token de quem chama não foi cancelado, quem
            // desistiu foi o HttpClient, esperando o Pagamento.
            // O que acontece no outro caso: o cliente desistiu; a exceção
            // sobe e vira 499 no ClientCancellationMiddleware da API.
            return null;
        }
    }

    private sealed record AuthorizePaymentRequest(Guid OrderId, decimal Amount);
}
