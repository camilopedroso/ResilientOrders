# O health check que derrubaria tudo

![Capa: série em público, passo 4, health checks. O health check que derrubaria tudo: o Pagamento cai, e as três instâncias dos Pedidos saem do ar junto, porque o ready delas dependia dele](imagens/04-capa.png)

Até aqui, a série olhou para dentro de uma requisição: o Pagamento lento, o erro que vira 503, o log que conta o que aconteceu. Este passo olha de fora.

Em produção, um serviço raramente roda sozinho. Ficam várias cópias dele no ar, as **instâncias** (ou réplicas), e na frente delas há alguém que distribui as requisições: um **load balancer** (o balanceador de carga, que reparte o tráfego entre as cópias) ou um **orquestrador** como o **Kubernetes** (a plataforma que sobe os containers, vigia cada um e reinicia o que travou). Esse alguém precisa responder o tempo todo a uma pergunta: **para qual instância eu mando esta requisição?**

Se ele manda para uma instância que perdeu o banco, a requisição falha. Se ele não percebe que um processo travou, o processo fica lá, ocupando lugar, sem atender ninguém. O **health check** (a checagem de saúde) é como a instância responde: um endereço que ela mesma expõe, dizendo como está.

E aqui mora a armadilha que dá nome ao post: **um health check mal pensado pode tirar do ar todas as instâncias de uma vez, por causa de um serviço que nem é delas**.

## Duas perguntas, dois endereços

O orquestrador faz, na verdade, duas perguntas diferentes, e cada uma ganhou o seu endereço na API:

![Tabela: as duas perguntas do health check. /health/live pergunta se o processo está vivo; aqui, não checa nada; se falhar, o orquestrador reinicia o processo. /health/ready pergunta se pode mandar tráfego; aqui, checa o banco; se falhar, o orquestrador tira a instância do balanceamento, sem reiniciar, e volta a mandar tráfego quando ela responder de novo. O Pagamento não entra em nenhum dos dois.](imagens/04-duas-perguntas.png)

- **/health/live**, a pergunta "o processo está vivo?". Se a resposta for não, a saída é reiniciá-lo.
- **/health/ready**, a pergunta "posso mandar tráfego para esta instância?". Se for não, ela sai do balanceamento por um tempo, sem ser reiniciada, e volta quando responder sim.

A resposta é a mais simples possível: o status 200 com o texto **Healthy**, ou o 503 (o "estou sem condições agora", o mesmo do post 02) com **Unhealthy**. Com o banco no ar e com ele parado (só os cabeçalhos que interessam):

![O /health/ready com o banco no ar e com ele parado: $ curl -i http://localhost:5139/health/ready HTTP/1.1 200 OK Content-Type: text/plain Healthy $ docker compose stop db $ curl -i http://localhost:5139/health/ready HTTP/1.1 503 Service Unavailable Content-Type: text/plain Unhealthy](../../codigo/04/04-codigo-curl-ready.png)

Com o banco parado, o **/health/live** continua respondendo 200. E não foi descuido: se o live checasse o banco, uma queda do banco faria o orquestrador reiniciar todas as instâncias. Só que reiniciar não conserta o banco. As instâncias voltariam, o banco continuaria fora, o live falharia de novo, e o orquestrador reiniciaria outra vez, num ciclo sem fim. Pior: aqui, a API aplica os scripts do banco ao subir, e sem banco ela nem sobe. **O live só deve falhar quando reiniciar resolve.**

## A armadilha: o Pagamento fora do ready

O plano deste passo dizia, desde o primeiro dia: "**/health/ready** com o banco e o Pagamento". Parecia óbvio. Os Pedidos precisam do Pagamento para fechar um pedido, então o ready deveria checar se ele responde, certo?

Na proposta do passo, a IA apontou o problema, e concordei na hora. Imagine três instâncias dos Pedidos e o Pagamento caindo:

![Diagrama da falha em cascata. Com o Pagamento no ready, o Pagamento cai, o ready das três instâncias dos Pedidos falha ao mesmo tempo, e o orquestrador tira as três do balanceamento: até o GET de um pedido, que não precisa do Pagamento, passa a falhar. Com o ready só no banco, o Pagamento cai, as três instâncias continuam no ar, o GET funciona e o POST responde 503 Payment.Unavailable, um erro claro.](imagens/04-cascata.png)

1. O Pagamento cai.
2. O ready das três instâncias passa a responder 503, todas ao mesmo tempo, porque todas checam o mesmo Pagamento.
3. O orquestrador faz exatamente o que deve: tira do balanceamento cada instância que não está pronta. As três.
4. Não sobra ninguém para atender. O **GET** de um pedido, que só lê o banco e nem conversa com o Pagamento, passa a falhar também.

É a **falha em cascata**, o problema que esta série inteira tenta evitar, provocada pela ferramenta que deveria proteger o serviço. E tem um detalhe que dói: desde o post 02, os Pedidos sabiam responder à queda do Pagamento com um 503 **Payment.Unavailable**, um erro claro e com código estável. Com o Pagamento no ready, quem chamasse a API não receberia nem isso, porque não haveria instância nenhuma para responder.

A regra que ficou: **o ready só olha o que é da própria instância e sem o qual ela não serve a nada**. O banco entra: sem ele, os Pedidos não gravam nem leem pedido algum. O Pagamento não entra: a queda dele é tratada em cada chamada, com o 503, e mais adiante com timeout, retry e circuit breaker.

E fora da demonstração o argumento fica ainda mais forte. Aqui, o Pagamento é um serviço simulado, mas, na vida real, um serviço de pagamento costuma ser um intermediário (um proxy): ele repassa a cobrança para um provedor externo, como um gateway de pagamento ou a adquirente do cartão, e registra cada transação num banco de dados. Quando ele falha, o problema pode estar no servidor do provedor, no banco que registra os pagamentos ou na rede entre os dois: longe dos Pedidos, e às vezes até fora da empresa. Reiniciar as instâncias dos Pedidos, ou tirá-las do tráfego, não conserta nada disso. **Um health check só deve levar a uma ação que resolva o problema que ele encontrou.**

E a pergunta que vem em seguida: "então ninguém fica sabendo que o Pagamento caiu?". Fica, e por outro caminho: cada chamada que falha deixa um Warning com **Payment.Unavailable** no log, e o painel técnico do post 03.4 mostra a taxa de erro subindo na hora. O health check responde a uma pergunta só, "mando tráfego para cá?", e não é ferramenta de monitoramento de dependências.

(Se um dia valer mostrar o Pagamento no health check, existe o caminho do meio: o status **Degraded**, que continua respondendo 200 e não tira a instância do ar. Por enquanto, nem precisa.)

## O que fizemos

### A checagem do banco

No .NET, uma checagem é uma classe que implementa a interface **IHealthCheck**: um método só, o **CheckHealthAsync**, que devolve um **HealthCheckResult** com um de três status: **Healthy**, **Degraded** ou **Unhealthy**. Para cada status há um método que cria o resultado: **HealthCheckResult.Healthy()**, **.Degraded()** e **.Unhealthy()**. A nossa checagem faz um **SELECT 1** e só usa o primeiro, porque a falha chega por outro caminho (já já explico qual):

![A checagem do banco, um SELECT 1. Código: internal sealed class DatabaseHealthCheck(NpgsqlDataSource dataSource) : IHealthCheck { private const string Sql = "SELECT 1"; public async Task<HealthCheckResult> CheckHealthAsync( HealthCheckContext context, CancellationToken cancellationToken = default) { await using NpgsqlCommand command = dataSource.CreateCommand(Sql); await command.ExecuteScalarAsync(cancellationToken); HealthCheckResult healthy = HealthCheckResult.Healthy(); return healthy; } }](../../codigo/04/04-codigo-health-check.png)

Três escolhas por trás dessas linhas:

- **O mesmo caminho das requisições.** O **NpgsqlDataSource** é o mesmo que o resto da aplicação usa, com o mesmo pool de conexões e a mesma connection string. Se a checagem consegue falar com o banco, uma requisição também consegue.
- **Barata, porque roda o tempo todo.** A checagem roda a cada poucos segundos, em cada instância. Uma consulta pesada no health check vira carga constante no banco; o **SELECT 1** só pergunta "você está aí?".
- **Nenhum try/catch.** Se o banco está fora, o comando lança uma exceção, e o serviço de health checks do .NET a captura, marca a checagem como **Unhealthy** e guarda a exceção junto. Tratar aqui seria repetir o que o framework já faz.

Existe um pacote pronto para isso (o **AspNetCore.HealthChecks.NpgSql**). A diferença está no que se ganha: com 15 linhas nossas, o projeto não ganha dependência nova, e quem lê vê o que acontece por dentro.

(No próximo post, essa classe ganha uma linha a mais, e ela tem uma boa história.)

### O registro

A checagem é registrada junto com o resto da camada de infraestrutura:

![O registro da checagem, com a etiqueta ready e o timeout. Código: services.AddHealthChecks() .AddCheck<DatabaseHealthCheck>( "database", tags: [ReadinessTag], timeout: DatabaseCheckTimeout);](../../codigo/04/04-codigo-registro.png)

- **"database"** é o nome da checagem, que aparece no resultado.
- **tags** é uma etiqueta, **"ready"**: é por ela que o endpoint de prontidão escolhe o que rodar.
- **timeout** é de 5 segundos. Sem ele, um banco travado prenderia a checagem pelos 15 segundos do timeout de conexão do Npgsql (o driver do PostgreSQL para .NET); com ele, a resposta vem antes: **Unhealthy**.

### Os dois endpoints

Os endereços são mapeados com o **MapHealthChecks**, do próprio ASP.NET Core (trecho simplificado):

![Os dois endpoints, cada um com o seu Predicate. Código: HealthCheckOptions liveOptions = new() { Predicate = _ => false }; HealthCheckOptions readyOptions = new() { Predicate = IsReadinessCheck }; endpoints.MapHealthChecks("/health/live", liveOptions); endpoints.MapHealthChecks("/health/ready", readyOptions);](../../codigo/04/04-codigo-endpoints.png)

O **Predicate** é uma função que escolhe quais checagens rodam em cada endereço. No live, **_ => false** recusa todas: o endereço responde 200 sem consultar nada, porque, se a API consegue responder, o processo está vivo. No ready, **IsReadinessCheck** escolhe as que têm a etiqueta **"ready"** (hoje, só o banco).

### Por que não um controller?

Se a API inteira usa controllers, por que os health checks ficaram de fora deles? A escolha tem três motivos:

- **O MapHealthChecks já faz o trabalho todo.** Ele roda as checagens filtradas pelo **Predicate**, aplica o timeout de cada uma, transforma uma exceção em **Unhealthy** e traduz o resultado em 200 ou 503. Num controller, tudo isso seria código nosso, para escrever, manter e testar.
- **Não é parte da API de negócio.** Os controllers são o contrato com quem faz pedidos. O **/health** é para a infraestrutura (o compose, o load balancer, o Kubernetes) e fica fora das convenções dos controllers, como o formato de erro com **errorCodes** do post 02.
- **É mais leve.** A checagem chega a cada poucos segundos. Mapeada direto, ela não passa pelo caminho do MVC (escolher a action, ler o corpo, rodar os filtros).

Os dois convivem sem atrito: no **Program.cs**, o **MapControllers()** e o **MapHealthEndpoints()** vêm um depois do outro.

## E se um dia o banco mudar?

O **Npgsql** dentro da classe da checagem puxa uma pergunta que todo time encara um dia: se o banco for trocado, digamos, pelo SQL Server, quanto do código muda? Muda, mas só numa camada:

![Tabela: o que mudaria numa troca do PostgreSQL pelo SQL Server. Muda, na Infrastructure: o DependencyInjection (o NpgsqlDataSource), o UnitOfWork, o OrderQueries e o SchemaMigrator (os tipos do ADO.NET e o SQL), os scripts .sql, o DatabaseTracing (os nomes dos spans), o tipo do comando na DatabaseHealthCheck e o banco dos testes. Muda uma linha na API: a fonte de spans do OpenTelemetry. Não muda: o Domain, a Application, os controllers, os endpoints /health e o que eles respondem.](imagens/04-troca-de-banco.png)

Trocar de banco é um projeto grande em qualquer empresa, e o pesadelo é descobrir, no meio dele, que o banco vazou para todo lado: uma consulta escrita direto num controller, um tipo do driver numa regra de negócio. Aqui, a troca tem tamanho conhecido antes de começar: uma camada, a **Infrastructure**, e uma linha de configuração. O Domain e a Application só conhecem interfaces, como **IUnitOfWork** e **IOrderQueries**, e não sabem que banco existe por trás delas.

E o melhor: **isso é garantido, não combinado**. Desde o começo da série, o projeto tem testes de arquitetura, escritos com o **NetArchTest** (uma biblioteca que inspeciona o código já compilado e confere regras de dependência entre as camadas). Um deles proíbe a API de usar o Npgsql:

![A regra de arquitetura que proíbe a API de usar o Npgsql. Código: Types.InAssembly(Layers.Api) .ShouldNot() .HaveDependencyOnAny("ResilientOrders.Domain.OrderAggregate", "ResilientOrders.Infrastructure.Persistence", "System.Data", "Npgsql") .GetResult() .ShouldPass( "a API trabalha com read models e contratos; as entidades " + "ficam na Application");](../../codigo/04/04-codigo-regra.png)

Para ver a regra trabalhar, tentei o atalho mais tentador deste passo: escrever a checagem do banco direto na API, com o Npgsql, sem passar pela Infrastructure. **O código compilou**, porque a API enxerga o Npgsql através da referência que tem para a Infrastructure. Quem barrou foi o teste:

![A falha do teste de arquitetura, apontando a classe que quebrou a regra: Com falha LayerDependencyTests.Api_Should_Not_Use_Domain_Entities_Or_Data_Access Expected result.IsSuccessful to be True because a API trabalha com read models e contratos; as entidades ficam na Application. Violações: ResilientOrders.Api.Common.Health.DatabaseHealthCheck, but found False.](../../codigo/04/04-codigo-falha.png)

O teste aponta a classe exata que quebrou a regra. **O compilador deixou passar; o teste, não.** É o mesmo teste que, lá no passo 1, pegou um enum do domínio vazando para a API. Ele custa quase nada para manter e vigia cada commit.

## Limites

- **O health check diz o que a instância vê, não o que o cliente sente.** Uma API respondendo em 10 segundos continua **Healthy**. Lentidão é assunto dos painéis de latência e, mais adiante, do timeout.
- **Um 200 não é promessa.** O ready diz que o banco respondeu agora; a próxima requisição ainda pode falhar. Ele reduz o tráfego mandado para instâncias com problema, não elimina as falhas.
- **Quem age é o orquestrador.** Neste projeto, o ambiente é o Docker Compose, e o compose sozinho não reinicia nem tira ninguém do tráfego. O próximo post mostra o que ele faz com essas respostas.

## O que vem pela frente

Um health check chamado a cada poucos segundos tem um efeito colateral: ele enche os logs e os traces. No próximo post, o **health check silencioso**: como tirar o **/health** do log e do APM sem perder o registro de quando a instância ficou fora do ar, o trace que aparecia sozinho a cada 10 segundos, e o compose checando a saúde dos containers sem instalar o **curl** na imagem.

## Links

- Repositório: https://github.com/camilopedroso/ResilientOrders
- Os health checks: https://github.com/camilopedroso/ResilientOrders/commit/409aa8b80d777c02c05b1698198abc63c3909de9

E você, **o health check dos seus serviços checa as dependências externas?** Já viu um derrubar tudo? Conta nos comentários.
