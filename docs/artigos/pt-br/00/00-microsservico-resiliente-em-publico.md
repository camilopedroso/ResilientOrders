# Construindo um microsserviço resiliente

![Construindo um microsserviço resiliente: o serviço de Pedidos ligado ao cliente, ao banco e à fila, com o Pagamento lento ou fora](imagens/00-capa.png)

Todo sistema distribuído tem um dia ruim. O serviço de pagamento fica lento, o banco demora a responder, a fila acumula mensagens, alguém faz deploy no meio da tarde. A pergunta não é *se* uma dependência vai falhar, e sim *o que o meu serviço faz quando ela falhar*: espera para sempre, derruba quem o chama, cobra o cliente duas vezes?

Resiliência é a resposta para essa pergunta. E eu quero estudá-la do jeito que mais ensina: construindo.

## A série

Vou construir, passo a passo, um microsserviço de **Pedidos**. Ele começa sem nenhuma proteção. A cada passo, entra um padrão de resiliência (timeout, retry, circuit breaker, idempotência, outbox...), sempre no mesmo ciclo:

1. **Mostrar o problema**, com uma falha real: um teste ou uma requisição que quebra *antes* da mudança.
2. **Implementar o padrão**, com testes que provam o comportamento novo.
3. **Publicar um artigo** como este, com o link do commit que fechou o passo.

Todo o código fica num repositório público. Você pode ler cada mudança no commit, rodar o projeto na sua máquina e discordar das minhas decisões nos comentários (por favor, discorde).

## O domínio

![O domínio: o serviço de Pedidos, o PostgreSQL e, nos próximos passos, o Pagamento simulado e a mensageria com fila](imagens/00-dominio.png)

O serviço registra pedidos: um cliente, uma lista de itens, quantidade e preço unitário de cada um, e um total calculado pelo próprio pedido. No próximo passo, ele vai passar a chamar um serviço de **Pagamento simulado**, em que eu controlo a latência, a taxa de erro e a indisponibilidade. É esse vizinho instável que vai motivar quase tudo o que vem depois.

Duas simplificações conscientes, porque não ensinam nada de resiliência:

- **Não há cadastro de produtos.** O produto é só um identificador, e o preço vem na requisição. Um catálogo seria mais uma tela de CRUD, não mais uma lição.
- **Não há autenticação.** É importante num sistema real, mas desviaria o foco da série.

## A arquitetura

![A arquitetura: as camadas com as dependências apontando para dentro e o caminho de um comando pelos decorators](imagens/00-arquitetura.png)

O passo 0 foi montar o esqueleto, e ele já tem mais decisões do que parece:

- **Clean Architecture com CQRS sem mediator.** Os comandos e as queries têm handlers próprios, e o comportamento transversal (log e validação, por enquanto) entra por *decorators* que envolvem os handlers: **LoggingDecorator → ValidationDecorator → handler**. Sem biblioteca de mediator: são poucas interfaces, e dá para ler a cadeia inteira.
- **Falhas esperadas são valores, não exceções.** O handler devolve um **Result<T>**: ou o pedido, ou uma lista de erros com códigos estáveis (**Order.NoItems**, **Order.InvalidUnitPriceDecimalPlaces**). A exceção fica para o que é de fato inesperado.
- **ADO NET com PostgreSQL**, no lugar de Entity Framework com SQL Server. Nos testes que fiz, o ADO NET gastou menos memória, e o container do PostgreSQL é bem mais leve que o do SQL Server. Essa economia vai pagar a conta do passo de observabilidade, quando o Elasticsearch, o Kibana e o APM Server subirem no mesmo Docker Compose. De quebra, o SQL fica explícito, o que vai ajudar a mostrar a transação do outbox e o retry do banco. Onde o PostgreSQL difere do SQL Server, o código tem um comentário dizendo como seria em T-SQL.
- **Testes com banco de verdade.** Os testes de integração sobem um PostgreSQL num container (Testcontainers), em vez de um banco em memória que se comporta diferente do real.

Para rodar, basta o Docker: **docker compose up --build** sobe o PostgreSQL e a API, e a API cria as tabelas sozinha. O repositório tem um arquivo **.rest** com um tour pelos endpoints, do caminho feliz aos erros.

## Uma regra que o compilador não vê

O detalhe do passo 0 de que mais gostei foram os **testes de arquitetura**. O CQRS diz que uma query lê pelo lado de leitura e nunca toca no repositório do lado de escrita. Mas se alguém injetar o repositório num query handler, o código compila normalmente.

Com o NetArchTest, essa regra vira um teste. Fiz a violação só para ver o teste reclamar, e o resultado foi este:

![A falha do teste de arquitetura: Queries_Should_Not_Use_The_Write_Side(writeSide: IOrderRepository) [FAIL] Expected result.IsSuccessful to be True because as queries leem pelas projeções I*Queries, nunca pelos agregados nem pela unit of work (CQRS). Violações: ResilientOrders.Application.Orders.Queries.GetOrderById.GetOrderByIdQueryHandler](../../codigo/00/00-teste-arquitetura.png)

O teste diz qual regra foi quebrada, por quê, e exatamente qual classe corrigir. Ao todo, o passo 0 termina com 83 testes: domínio, application, integração com o banco, integração da API e arquitetura. A partir daqui, o código novo precisa passar por eles **sem mudar os testes**. Um teste de arquitetura só muda junto com uma decisão de arquitetura.

## Um projeto a quatro mãos (duas delas, de uma IA)

Este projeto começou com uma pergunta de entrevista. Um amigo foi perguntado sobre resiliência em microsserviços, e eu fiquei pensando em como eu responderia. Fiz a mesma pergunta ao Claude, a IA da Anthropic, e contei qual seria a minha resposta. Dessa conversa saiu um plano de estudos e, logo depois, a ideia de compartilhar a jornada aqui.

As decisões de fundo são minhas, e muitas das medidas de resiliência da série eu aprendi em produção, ao longo da carreira: limite de requisições por IP, deduplicação, erros estruturados com códigos estáveis, retry só para erros temporários. Aqui, cada uma vai virar um passo. O Claude trouxe alternativas, com o custo de cada uma, e escreveu a maior parte do código e dos testes, sempre um passo por vez e com a minha revisão antes de cada commit.

É a primeira vez que eu uso uma IA para programar de verdade, e como essa parceria funciona merece um texto próprio: conto os detalhes num post separado.

## O que vem pela frente

O próximo passo é provocar o problema: os Pedidos vão chamar o Pagamento sem nenhuma proteção, e eu vou mostrar o que acontece quando o Pagamento fica lento ou cai. Depois disso, um padrão por vez:

- **Falha controlada:** respostas de erro padronizadas e um handler global de exceções.
- **Observabilidade:** OpenTelemetry e Elastic Stack, com logs estruturados para dashboards no Kibana e histórico de latência, para cada passo seguinte mostrar o seu efeito nos traces.
- **Health checks, timeout, retry com backoff e jitter, circuit breaker.**
- **Idempotência**, para uma requisição repetida não cobrar o cliente duas vezes.
- **Outbox, fila, dead letter e saga com compensação.**
- **Rate limiting, graceful shutdown e várias réplicas.**

## Links

- Repositório: https://github.com/camilopedroso/ResilientOrders
- Commit que fecha o passo 0: https://github.com/camilopedroso/ResilientOrders/commit/8f4a386a4e18e1e433b5cc4de5f5985a4a61cf4b

Uma pergunta para começar: **qual falha de dependência já derrubou um serviço seu?** Foi lentidão, indisponibilidade, mensagem duplicada? Conta nos comentários. Quero usar casos reais nos próximos artigos.
