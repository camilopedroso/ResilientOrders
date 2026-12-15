using Microsoft.AspNetCore.HttpLogging;
using ResilientOrders.PaymentService.Observability;
using ResilientOrders.PaymentService.Payments;
using ResilientOrders.PaymentService.Simulation;

// O Pagamento simulado: uma dependência instável sob controle. Com ele, cada
// passo da série consegue provocar lentidão, erros e indisponibilidade de
// propósito e mostrar o efeito no Pedidos. Minimal API, e não controllers como
// no Pedidos: são só três endpoints, sem camadas.

// Com --healthcheck <url>, o processo só confere a saúde do Pagamento que já
// está rodando no container e termina (o healthcheck do compose.yaml).
int? healthCheckExitCode = await HealthCheckCommand.RunIfRequestedAsync(args);
if (healthCheckExitCode is int exitCode)
{
    return exitCode;
}

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Sem a seção no appsettings, o serviço começa saudável.
SimulationSettings initialSettings = builder.Configuration
    .GetSection(SimulationSettings.SectionName)
    .Get<SimulationSettings>()
    ?? SimulationSettings.Healthy;

Dictionary<string, string[]> settingsErrors = initialSettings.Validate();
if (settingsErrors.Count > 0)
{
    // Configuração inválida derruba a subida, em vez de simular algo diferente
    // do pedido.
    string details =
        string.Join(" ", settingsErrors.SelectMany(error => error.Value));
    throw new InvalidOperationException(
        $"Seção '{SimulationSettings.SectionName}' inválida: {details}");
}

// As configurações iniciais vão direto para o simulador, sem passar pelo
// container. Registradas como serviço, a minimal API passaria a tratar todo
// parâmetro SimulationSettings como serviço, e o PUT /api/simulation receberia
// as configurações atuais em vez do corpo da requisição.
builder.Services.AddSingleton(serviceProvider =>
    new PaymentSimulator(
        initialSettings,
        serviceProvider.GetRequiredService<ILogger<PaymentSimulator>>()));
builder.Services.AddProblemDetails();

// O log de todo request e resposta, como na API (ver o AddPresentation de
// lá): uma entrada só por requisição, com os dois corpos. É o registro da
// conversa do lado de quem recebeu: mostra o que chegou de fato ao Pagamento.
builder.Services.AddHttpLogging(options =>
{
    options.LoggingFields = HttpLoggingFields.All;
    options.CombineLogs = true;
    options.RequestBodyLogLimit = 32 * 1024;
    options.ResponseBodyLogLimit = 32 * 1024;
});

// Traces e logs para o Elastic, por OTLP, quando o coletor está configurado.
builder.AddObservability();

// O /health/live, sem checagem nenhuma: o Pagamento não tem banco nem
// dependência, então "responde" já é "está vivo".
builder.Services.AddHealthChecks();

WebApplication app = builder.Build();

// Primeiro do pipeline, para ver a resposta final de cada requisição.
app.UseHttpLogging();

app.MapPaymentEndpoints();
app.MapSimulationEndpoints();

// Fora do HTTP logging, como na API: a checagem chega a cada poucos
// segundos. O estado da simulação não muda a resposta: "fora do ar" é o
// que o Pagamento finge para os Pedidos, não um problema do processo.
app.MapHealthChecks(HealthPaths.Live)
   .WithHttpLogging(HttpLoggingFields.None);

await app.RunAsync();

return 0;
