using ResilientOrders.Api;
using ResilientOrders.Api.Common.Errors;
using ResilientOrders.Application;
using ResilientOrders.Infrastructure;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddPresentation()
                .AddApplication()
                .AddInfrastructure(builder.Configuration);

WebApplication app = builder.Build();

// Aplica os scripts SQL pendentes antes de a API receber a primeira requisição.
// Se o banco não estiver acessível, a API não sobe: no compose, ela espera o
// health check do PostgreSQL. Com várias réplicas subindo juntas (passo 14),
// isso será revisto.
await app.Services.MigrateDatabaseAsync();

// Primeiro do pipeline: uma exceção que escapa de qualquer etapa seguinte
// chega ao GlobalExceptionHandler. No Development, ele vem depois da página de
// exceção do desenvolvedor que o ASP.NET Core põe na frente, então responde
// antes dela: a API responde igual em qualquer ambiente, sem stack trace.
app.UseExceptionHandler();

// Logo depois: o cancelamento pedido pelo cliente vira 499 com log
// Information, antes de chegar ao handler de exceções.
app.UseMiddleware<ClientCancellationMiddleware>();

app.MapControllers();

await app.RunAsync();
