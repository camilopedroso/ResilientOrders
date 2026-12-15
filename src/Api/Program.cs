using ResilientOrders.Api;
using ResilientOrders.Api.Common.Errors;
using ResilientOrders.Api.Common.Health;
using ResilientOrders.Api.Common.Logging;
using ResilientOrders.Api.Common.Observability;
using ResilientOrders.Application;
using ResilientOrders.Infrastructure;

// Com --healthcheck <url>, o processo só confere a saúde da API que já está
// rodando no container e termina (o healthcheck do compose.yaml). Vem antes
// de tudo: a checagem não monta o host, não aplica scripts e não loga.
int? healthCheckExitCode = await HealthCheckCommand.RunIfRequestedAsync(args);
if (healthCheckExitCode is int exitCode)
{
    return exitCode;
}

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddPresentation()
                .AddApplication()
                .AddInfrastructure(builder.Configuration);

// Traces e logs para o Elastic, por OTLP, quando o coletor está configurado.
builder.AddObservability();

WebApplication app = builder.Build();

// Aplica os scripts SQL pendentes antes de a API receber a primeira requisição.
// Se o banco não estiver acessível, a API não sobe: no compose, ela espera o
// health check do PostgreSQL. Com várias réplicas subindo juntas (passo 14),
// isso será revisto.
await app.Services.MigrateDatabaseAsync();

// Primeiro do pipeline: o log de todo request e resposta. Na frente de tudo,
// ele vê a resposta final, inclusive o 500 do GlobalExceptionHandler e o 499
// do cancelamento, que são escritos pelas etapas seguintes.
app.UseHttpLogging();

// O trace id em toda resposta, no header X-Trace-Id.
app.UseMiddleware<TraceIdHeaderMiddleware>();

// Em seguida: uma exceção que escapa de qualquer etapa seguinte chega ao
// GlobalExceptionHandler. No Development, ele vem depois da página de exceção
// do desenvolvedor que o ASP.NET Core põe na frente, então responde antes
// dela: a API responde igual em qualquer ambiente, sem stack trace.
app.UseExceptionHandler();

// Logo depois: o cancelamento pedido pelo cliente vira 499 com log
// Information, antes de chegar ao handler de exceções.
app.UseMiddleware<ClientCancellationMiddleware>();

app.MapControllers();

// /health/live e /health/ready, para quem decide se a instância recebe
// tráfego ou precisa ser reiniciada.
app.MapHealthEndpoints();

await app.RunAsync();

return 0;
