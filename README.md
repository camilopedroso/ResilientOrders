# ResilientOrders

Um microsserviço de **Pedidos** construído passo a passo, em público, para estudar resiliência na prática.

O serviço começa sem nenhuma proteção. A cada passo, um padrão de resiliência entra no código, junto com uma falha real que mostra o problema que ele resolve e testes que provam o comportamento novo. Cada passo vira um artigo explicando o que foi feito e por quê.

## Arquitetura

- **Clean Architecture** com CQRS **sem mediator**: handlers próprios, `Result<T>` em vez de exceções para falhas esperadas, decorators de logging e validação.
- **Camadas** (`src/`):
  - `ResilientOrders.Domain`: o agregado `Order` e as regras de negócio, sem dependências externas.
  - `ResilientOrders.Application`: comandos e queries por feature e os seus handlers.
  - `ResilientOrders.Infrastructure`: persistência com ADO.NET e PostgreSQL.
  - `ResilientOrders.Contracts`: os modelos de requisição e resposta da API.
  - `ResilientOrders.Api`: a API HTTP.
- **Pagamento simulado** (`src/PaymentService`): um serviço à parte, que o Pedidos chama por HTTP. Latência, taxa de
  erro e indisponibilidade são configuráveis com ele no ar, para cada passo provocar a falha que quer mostrar.

## Fora do escopo

Só entra o que serve ao estudo de resiliência:

- **Cadastro de produtos:** o `productId` é só uma referência, e o preço vem na requisição.
- **Autenticação:** a API não pede token.

## Stack

.NET 10, ASP.NET Core, ADO.NET (Npgsql) + PostgreSQL, Docker Compose, xUnit + Testcontainers, OpenTelemetry e Elastic Stack (Elasticsearch, Kibana e o EDOT Collector). Polly / `Microsoft.Extensions.Http.Resilience` entra quando chegar a vez dele.

## Roteiro

| Passo | Tema |
|---|---|
| 0 | Esqueleto: camadas, domínio, CQRS, persistência e API |
| 1 | O problema: chamar um serviço de Pagamento sem proteção |
| 2 | Falha controlada: ProblemDetails e handler global de exceções |
| 3 | Observabilidade: OpenTelemetry e Elastic Stack (logs, traces e painéis no Kibana) |
| 4 | Health checks |
| 5 | Timeout |
| 6 | Retry com backoff exponencial e jitter |
| 7 | Circuit breaker |
| 8 | Idempotência |
| 9 | Outbox + fila |
| 10 | Dead letter |
| 11 | Saga com compensação |
| 12 | Rate limiting |
| 13 | Graceful shutdown |
| 14 | Várias réplicas |

## Como compilar

Requer o SDK do .NET 10.

```bash
dotnet build
```

## Como rodar

Requer o Docker. Sobe o PostgreSQL, a API, o Pagamento simulado e a observabilidade (Elasticsearch, Kibana e o
EDOT Collector); a API cria as tabelas sozinha ao subir. Os serviços do Elastic ocupam até cerca de 4 GB de memória.

```bash
docker compose up --build
```

A API fica em `http://localhost:5139`. Para chamá-la, [`_requests/orders.rest`](_requests/orders.rest) é um tour
guiado pelos endpoints, do caminho feliz aos erros, para a extensão
[REST Client](https://marketplace.visualstudio.com/items?itemName=humao.rest-client) do VS Code: basta clicar em
"Send Request" acima de cada requisição.

O Pagamento simulado fica em `http://localhost:5140`. Ele responde com a latência, a taxa de erro e a
indisponibilidade que você configurar com ele no ar: [`_requests/payments.rest`](_requests/payments.rest) mostra como.

O Kibana fica em `http://localhost:5601` (leva um ou dois minutos para subir). Os logs, traces e métricas chegam
a ele pelo EDOT Collector, que recebe OpenTelemetry (OTLP) nas portas 4317 (gRPC) e 4318 (HTTP); a configuração,
comentada, está em [`observability/edot-collector.yml`](observability/edot-collector.yml). Para subir só a
observabilidade:

```bash
docker compose up elasticsearch kibana edot-collector
```

## Como testar

Requer o Docker: os testes de integração sobem um PostgreSQL de verdade, com Testcontainers.

```bash
dotnet test
```
