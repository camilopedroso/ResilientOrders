using System.Net;

namespace ResilientOrders.Api.IntegrationTests;

/// <summary>
///     Faz o papel da rede até o Pagamento: o <c>PaymentGateway</c> de verdade
///     continua no caminho, mas a resposta vem daqui, sem nenhum serviço
///     rodando. O teste escolhe o status com <see cref="StatusCode"/>, quanto
///     o Pagamento demora com <see cref="Delay"/> e, com
///     <see cref="Exception"/>, uma falha que ninguém previu.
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

    /// <summary>
    ///     Lançada no lugar da resposta, depois do <see cref="Delay"/>: sobe
    ///     pelo <c>PaymentGateway</c> e pelo handler até a API.
    /// </summary>
    public Exception? Exception { get; set; }

    public void Reset()
    {
        StatusCode = HttpStatusCode.OK;
        Delay = TimeSpan.Zero;
        Exception = null;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (Delay > TimeSpan.Zero)
        {
            await Task.Delay(Delay, cancellationToken);
        }

        if (Exception is not null)
        {
            throw Exception;
        }

        HttpResponseMessage response = new(StatusCode);

        return response;
    }
}
