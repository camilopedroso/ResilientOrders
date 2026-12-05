using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace ResilientOrders.PaymentService.IntegrationTests;

/// <summary>
///     Roda o Pagamento simulado em memória. Cada teste cria a sua instância,
///     porque a simulação é um estado do serviço inteiro: um teste que o deixa
///     "fora do ar" não pode afetar os outros.
/// </summary>
public sealed class PaymentServiceFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Logging:LogLevel:Default", "Warning");

        // Os logs ficam guardados em memória, para os testes que conferem o
        // que foi logado: os do próprio Pagamento e o do HTTP logging, que
        // o appsettings.json já deixa em Information.
        builder.UseSetting("Logging:LogLevel:ResilientOrders", "Information");
        builder.ConfigureLogging(logging => logging.AddFakeLogging());
    }
}
