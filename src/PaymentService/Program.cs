using ResilientOrders.PaymentService.Observability;
using ResilientOrders.PaymentService.Payments;
using ResilientOrders.PaymentService.Simulation;

// O Pagamento simulado: uma dependência instável sob controle. Com ele, cada
// passo da série consegue provocar lentidão, erros e indisponibilidade de
// propósito e mostrar o efeito no Pedidos. Minimal API, e não controllers como
// no Pedidos: são só três endpoints, sem camadas.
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

// Traces e logs para o Elastic, por OTLP, quando o coletor está configurado.
builder.AddObservability();

WebApplication app = builder.Build();

app.MapPaymentEndpoints();
app.MapSimulationEndpoints();

await app.RunAsync();
