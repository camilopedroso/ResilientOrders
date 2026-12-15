using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace ResilientOrders.Tests.Shared;

/// <summary>
///     Um servidor HTTP de verdade, numa porta livre do 127.0.0.1, que
///     responde como um health check: <c>/healthy</c> com 200 e
///     <c>/unhealthy</c> com 503. Serve aos testes do modo
///     <c>--healthcheck</c>, que fazem uma requisição pela rede, como o
///     Docker faz dentro do container.
/// </summary>
/// <remarks>
///     Incluído por link nos projetos de testes da API e do Pagamento.
/// </remarks>
public sealed class StubHealthServer : IAsyncDisposable
{
    private readonly WebApplication _app;

    private StubHealthServer(WebApplication app, string baseAddress)
    {
        _app = app;
        BaseAddress = baseAddress;
    }

    /// <summary>O endereço do servidor, sem a barra final.</summary>
    public string BaseAddress { get; }

    public static async Task<StubHealthServer> StartAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        // Porta 0: o sistema operacional escolhe uma livre.
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        WebApplication app = builder.Build();
        app.MapGet("/healthy", () => Results.Text("Healthy"));
        app.MapGet(
            "/unhealthy",
            () => Results.Text("Unhealthy", statusCode: 503));
        await app.StartAsync();

        // Depois de subir, a lista traz a porta que foi escolhida.
        string baseAddress = app.Urls.Single();
        StubHealthServer server = new(app, baseAddress);

        return server;
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}
