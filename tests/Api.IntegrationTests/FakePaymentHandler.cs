using System.Net;

namespace ResilientOrders.Api.IntegrationTests;

/// <summary>
///     Faz o papel da rede até o Pagamento: o <c>PaymentGateway</c> de verdade continua no caminho, mas a
///     resposta vem daqui, sem nenhum serviço rodando. O teste escolhe o status com <see cref="StatusCode"/>.
/// </summary>
/// <remarks>
///     Uma instância para a API inteira, dividida pelos testes da collection, que rodam um de cada vez.
///     Quem muda o status o devolve para 200 no fim (<see cref="Reset"/>).
/// </remarks>
public sealed class FakePaymentHandler : HttpMessageHandler
{
    public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;

    public void Reset() => StatusCode = HttpStatusCode.OK;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response = new(StatusCode);

        return Task.FromResult(response);
    }
}
