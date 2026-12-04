using ResilientOrders.Api;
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

app.MapControllers();

await app.RunAsync();
