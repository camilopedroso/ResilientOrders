using System.Net.Http.Json;
using ResilientOrders.Application.Common.Interfaces.Payments;

namespace ResilientOrders.Infrastructure.Payments;

/// <summary>
///     Chama o Pagamento por HTTP (<c>POST /api/payments</c>). Um typed client:
///     o <see cref="HttpClient"/> vem do <c>IHttpClientFactory</c>, já com o
///     endereço base configurado em
///     <see cref="DependencyInjection.AddInfrastructure"/>.
/// </summary>
/// <remarks>
///     <para>
///         <b>Sem nenhuma proteção, de propósito (passo 1).</b> O que falta
///         aqui, e o passo que traz cada coisa:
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
///         <item>
///             <b>Erros crus:</b> um status de erro vira
///             <see cref="HttpRequestException"/>, que sobe até a API e chega
///             ao cliente como um 500 genérico (passo 2).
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

    public async Task AuthorizeAsync(
        Guid orderId,
        decimal amount,
        CancellationToken cancellationToken)
    {
        // O contrato é do Pagamento; este record é a cópia do Pedidos. Os dois
        // serviços não dividem código: só o formato do JSON precisa bater.
        AuthorizePaymentRequest request = new(orderId, amount);

        using HttpResponseMessage response = await httpClient.PostAsJsonAsync(
            AuthorizePath,
            request,
            cancellationToken);

        // 500, 503 ou qualquer outro status de erro vira HttpRequestException,
        // sem tratamento nenhum. O corpo da resposta (o paymentId) não é lido:
        // o pedido ainda não guarda o pagamento.
        response.EnsureSuccessStatusCode();
    }

    private sealed record AuthorizePaymentRequest(Guid OrderId, decimal Amount);
}
