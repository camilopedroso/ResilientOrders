using System.Net;

namespace ResilientOrders.Api.IntegrationTests;

/// <summary>
///     Faz o papel da rede até o Pagamento: o <c>PaymentGateway</c> de verdade
///     continua no caminho, mas a resposta vem daqui, sem nenhum serviço
///     rodando. O teste escolhe o status com <see cref="StatusCode"/> e quanto
///     o Pagamento demora com <see cref="Delay"/>.
/// </summary>
/// <remarks>
///     Uma instância para a API inteira, dividida pelos testes da collection,
///     que rodam um de cada vez. Quem muda o comportamento o devolve ao padrão
///     no fim (<see cref="Reset"/>).
/// </remarks>
public sealed class FakePaymentHandler : HttpMessageHandler
{
    public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;

    public TimeSpan Delay { get; set; } = TimeSpan.Zero;

    public void Reset()
    {
        StatusCode = HttpStatusCode.OK;
        Delay = TimeSpan.Zero;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (Delay > TimeSpan.Zero)
        {
            await Task.Delay(Delay, cancellationToken);
        }

        HttpResponseMessage response = new(StatusCode);

        return response;
    }
}
