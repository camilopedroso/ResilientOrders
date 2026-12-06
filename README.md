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

## Observabilidade

### Subir e abrir o Kibana

O Kibana fica em `http://localhost:5601` (leva um ou dois minutos para subir). Para subir só a observabilidade:

```bash
docker compose up elasticsearch kibana kibana-setup edot-collector
```

O serviço `kibana-setup` do compose roda uma vez ao subir e deixa tudo pronto, sem passos à mão: o data view, as
colunas do Discover, o transform do último status e os dashboards (o script, comentado, está em
[`observability/kibana-setup.sh`](observability/kibana-setup.sh)). Pode rodar quantas vezes for preciso: cada execução
grava o mesmo resultado por cima do anterior.

### Como os dados chegam

A API e o Pagamento mandam traces, logs e métricas por OpenTelemetry (OTLP) ao EDOT Collector, nas portas 4317 (gRPC)
e 4318 (HTTP), e ele os grava no Elasticsearch; a configuração, comentada, está em
[`observability/edot-collector.yml`](observability/edot-collector.yml). Os serviços só fazem isso quando a variável
`OTEL_EXPORTER_OTLP_ENDPOINT` existe: no compose ela aponta para `http://edot-collector:4317`; com `dotnet run`, o
`launchSettings.json` aponta para `http://localhost:4317`. Sem ela (nos testes, por exemplo), o OpenTelemetry fica
desligado. Tudo leva o nome do serviço (`resilient-orders-api` ou `resilient-orders-payment`) e a versão com o hash do
commit (`service.version`, por exemplo `1.0.0+729313a...`), para ligar uma mudança de latência ao commit que entrou no
ar.

### Logs

Os logs da aplicação ficam num data stream próprio, `logs-resilientorders.otel-default`, separado pelo coletor. Os
logs de quando um serviço sobe ou para ("Application started", "Application is shutting down") vão para
`logs-resilientorders.lifecycle.otel-default`, fora do caminho. O **Discover** já abre no data view
**ResilientOrders**, só com os logs da aplicação, com as colunas `service.name`, `event_name`, `log.level`,
`CustomerId`, `OrderId` e `message`.

Os campos dos logs ficam em `attributes.*` e também atendem pelo nome curto (`CustomerId`, `Total`, `RequestBody`...).
Os valores em dinheiro (`Total` e `Amount`) são números (`double`), e não texto: o coletor os converte, e o
`kibana-setup` declara o tipo.

Para achar uma requisição: toda resposta da API traz o header `X-Trace-Id`, com o trace id (32 caracteres). No
Discover, busque por `trace_id : "<valor do X-Trace-Id>"`. Ou, no modo ES|QL:

```sql
FROM logs-resilientorders.otel-* | WHERE trace_id == "<valor do X-Trace-Id>" | SORT @timestamp
```

A busca traz os logs da API e do Pagamento daquela requisição, em ordem.

Quando a chamada ao Pagamento termina com exceção (container parado, cancelamento), aparece também um documento
com `event_name` igual a `exception` e sem nível. Ele não é um log: é o evento de exceção que o `HttpClient` grava
no span, transformado pelo coletor num erro da aba **Errors** do APM, com a mensagem e o stack trace. O coletor o
grava no data stream da aplicação, então ele aparece no data view ResilientOrders, junto dos logs da requisição. Para
deixá-lo de fora, filtre por `NOT attributes.processor.event : "error"`.

### Traces

O trace, com o tempo de cada etapa, fica em **Applications > Service inventory**, no serviço `resilient-orders-api`.
Quando o Pagamento falha, o motivo fica no atributo `error.type` do span da chamada (`503`, `name_resolution_error`,
`connection_error`...).

O tempo gasto no banco também fica no trace, e só nele (de propósito, sem log): o Npgsql cria um span para cada ida ao
PostgreSQL, com o comando e a tabela no nome. No `POST api/Orders` aparecem dois, em volta da chamada ao Pagamento:
`INSERT orders.orders, INSERT orders.order_items`, que grava o pedido como `Pending`, e `UPDATE orders.orders`, que o
marca como `Paid`. No `GET`, um, `SELECT orders.orders`. Quando o pool precisa abrir uma conexão nova, aparece também
um `CONNECT resilient_orders`. O SQL fica no atributo `db.query.text`, com os marcadores (`$1`, `$2`...) e nunca com
os valores; o coletor o copia para `db.statement`, o nome que a tela de APM procura. Os spans ficam em `traces-*`,
fora do data view ResilientOrders. Para vê-los no Discover, use o modo ES|QL:

```sql
FROM traces-* | WHERE trace_id == "<valor do X-Trace-Id>" | SORT @timestamp
  | KEEP @timestamp, name, scope.name, duration, attributes.db.query.text
```

A `duration` está em nanossegundos.

### Métricas

A API e o Pagamento também mandam as métricas do runtime do .NET (o meter `System.Runtime`, publicado pelo próprio
.NET desde a versão 9): tempo de CPU, memória (working set), GC e threads, a cada 60 segundos, para
`metrics-generic.otel-default`. A tabela de instâncias do APM continua mostrando N/A em CPU e memória: ela lê métricas
do host (`system.cpu.utilization`), que o SDK do .NET não gera. Os valores aparecem no dashboard técnico ou, no modo
ES|QL:

```sql
TS metrics-generic.otel-* | WHERE service.name LIKE "resilient-orders*"
  | STATS cpu = SUM(RATE(metrics.dotnet.process.cpu.time)) BY service.name, minuto = TBUCKET(1 minute)
```

O `cpu` é a fração de um núcleo (0,5 = meio núcleo ocupado). A memória fica em
`metrics.dotnet.process.memory.working_set`, em bytes.

### O último status de cada pedido

O `kibana-setup` também liga um transform do Elasticsearch que mantém o índice `resilientorders-order-status`, com
uma linha por pedido: o log mais recente dele (`OrderPlaced` ou `OrderStatusChanged`), com o status atual. Ele
responde "quais pedidos estão presos em `Pending`?", o que os logs, um a um, não respondem: um pedido pago também tem
um log com `Pending`. A linha de um pedido se atualiza cerca de 20 segundos depois do log. No modo ES|QL:

```sql
FROM resilientorders-order-status
  | WHERE attributes.Status == "Pending" AND @timestamp < NOW() - 1 minute
```

### Dashboards

Os dashboards ficam em **Analytics > Dashboards**, criados pelo `kibana-setup` a partir dos arquivos de
[`observability/dashboards/`](observability/dashboards/), um por dashboard, cada painel com a sua consulta ES|QL:

- **ResilientOrders: negócio**: o total pago, o valor dos pedidos por hora, os 10 clientes que mais pagaram e os
  pedidos presos em `Pending`, com um controle no topo para o limite (1 minuto, para a demonstração, ou 24 horas).
- **ResilientOrders: técnico**: a latência (p50, p95, p99) e o volume por caso de uso, a taxa de erro e os erros mais
  comuns, as chamadas ao Pagamento por status, a latência por versão (o hash do commit), a CPU e a memória de cada
  serviço. Para comparar períodos, use o seletor de período do Kibana.

Os arquivos são a fonte da verdade: uma mudança feita pela tela do Kibana é desfeita na próxima subida do compose, se
não voltar para o arquivo. Para gerar dados para os dois, a seção 5 de [`_requests/orders.rest`](_requests/orders.rest)
tem um roteiro.

### De onde vem cada painel

Cada painel aponta para o lugar exato do código que gera os seus dados:

| Dashboard | Painel | Dado | Campos | Onde nasce |
|---|---|---|---|---|
| Negócio | Total pago | Log `OrderStatusChanged` com `Status` = `Paid` | `Total` | [`PlaceOrderCommandHandler`](src/Application/Orders/Commands/PlaceOrder/PlaceOrderCommandHandler.cs), definido em [`OrderLogs`](src/Application/Orders/OrderLogs.cs) |
| Negócio | Valor dos pedidos por hora | Log `OrderPlaced` | `Total`, `@timestamp` | `PlaceOrderCommandHandler` (`OrderLogs`) |
| Negócio | Top 10 clientes | Log `OrderStatusChanged` com `Status` = `Paid` | `CustomerId`, `Total` | `PlaceOrderCommandHandler` (`OrderLogs`) |
| Negócio | Pedidos presos em Pending | Índice `resilientorders-order-status` (transform sobre `OrderPlaced` e `OrderStatusChanged`) | `OrderId`, `CustomerId`, `Status`, `Total`, `@timestamp` | `PlaceOrderCommandHandler` (`OrderLogs`) e o transform do [`kibana-setup.sh`](observability/kibana-setup.sh) |
| Técnico | Taxa de erro, volume, latência por caso de uso, latência por versão | Logs `RequestCompleted` e `RequestFailed` | `RequestName`, `ElapsedMs`, `service.version` | [`LoggingDecorator`](src/Application/Common/Decorators/LoggingDecorator.cs), definido em [`RequestLogs`](src/Application/Common/Decorators/RequestLogs.cs) |
| Técnico | Erros mais comuns | Log `RequestFailed` | `ErrorCodes` | `LoggingDecorator` (`RequestLogs`) |
| Técnico | Chamadas ao Pagamento por status, latência do Pagamento | Log `PaymentCallCompleted` | `StatusCode`, `ElapsedMs` | [`PaymentHttpLoggingHandler`](src/Infrastructure/Payments/PaymentHttpLoggingHandler.cs), definido em [`PaymentLogs`](src/Infrastructure/Payments/PaymentLogs.cs) |
| Técnico | CPU, memória | Métricas `dotnet.process.cpu.time` e `dotnet.process.memory.working_set` | `service.name` | O runtime do .NET, escutado no [`OpenTelemetrySetup`](src/Api/Common/Observability/OpenTelemetrySetup.cs) da API e no do Pagamento |

## Como testar

Requer o Docker: os testes de integração sobem um PostgreSQL de verdade, com Testcontainers.

```bash
dotnet test
```
