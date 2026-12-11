# "O cliente fez A, e a plataforma respondeu B"

![O cliente fez A, e a plataforma respondeu B: um pedido, sete entradas de log, todas ligadas pelo mesmo trace id](imagens/03-capa.png)

Quem já deu suporte a uma API conhece a conversa. Chega um chamado: "o cliente mandou o pedido certinho, e a plataforma respondeu errado". Do outro lado, alguém jura que o pedido veio torto. Sem o request e a resposta guardados, a discussão vira palavra contra palavra, e quem ganha é quem fala mais alto.

O passo 3 da série é a **observabilidade**: a capacidade de entender o que o serviço está fazendo olhando só para o que ele deixa registrado. É assunto grande demais para um post só, então ele vem em vários. Este é o primeiro, e trata da base de tudo: **os logs**. Os próximos falam de como montar o Elastic Stack, dos traces, de um problema com dinheiro que virou texto e dos painéis do Kibana.

## Antes de tudo: o que é um log estruturado

Um log é o diário de bordo do serviço: cada linha conta algo que aconteceu. O jeito mais comum de escrever é uma frase:

![Um log escrito como frase: Cliente 94fc4a60... fez o pedido 01a250cd... de 21.0 com 2 itens](../../codigo/03/03-log-frase.png)

Para uma pessoa lendo, está ótimo. Agora tente responder "o movimento caiu na última hora?" com milhares de frases assim. Seria preciso recortar o valor do meio de cada frase, torcendo para ninguém ter mudado o texto.

O log **estruturado** guarda a frase **e** cada valor num campo com nome próprio. É o que chega ao Elasticsearch, o banco onde os logs ficam guardados (resumido):

![O mesmo log, estruturado, como chega ao Elasticsearch. Código: { "event_name": "OrderPlaced", "message": "Cliente 94fc4a60... fez o pedido 01a250cd... de 21.0 com 2 itens, em Pending", "attributes.CustomerId": "94fc4a60-1f01-4046-b0b4-733fd6dfcd75", "attributes.OrderId": "01a250cd-a4d5-798f-95dc-bb239133cc4d", "attributes.Total": 21.0, "attributes.ItemCount": 2, "attributes.Status": "Pending", "trace_id": "12b5ec520cc2e970ad0332a16f830b4d" }](../../codigo/03/03-log-estruturado.png)

Agora "o movimento caiu?" é uma contagem das entradas **OrderPlaced** por hora, e o valor aproximado é uma soma do campo **Total**. "O que esse cliente andou fazendo?" é um filtro no **CustomerId**. Ninguém recorta texto. Essa é a ideia que atravessa o post inteiro: **cada informação que alguém vai querer somar, filtrar ou agrupar ganha um campo próprio**.

Você pode estar pensando: "número de venda se tira do banco, não do log". E está certo. **O banco é a fonte da verdade**: relatório financeiro, fechamento do mês e conciliação saem dele. O log pode perder uma entrada (o processo caiu na hora errada, o coletor estava fora do ar) e some quando a retenção apaga os dados antigos. O que o log dá é a **visão operacional**: como as coisas estão agora, quase em tempo real, sem pesar no banco de produção, e com o que o banco não guarda (quanto tempo levou, o que o cliente mandou, quantas vezes o Pagamento falhou). Os painéis feitos de logs são **highlights**, um resumo para acompanhar o movimento: servem para perceber que algo está errado às 14h, não para fechar o caixa.

E o **trace_id** no fim? Guarde esse nome: ele é o fio que costura tudo, e volta já, já.

## 1. Na borda: o request e a resposta, numa entrada só

A primeira peça é a mais direta: guardar **todo** request que chega à API e **toda** resposta que sai, com os corpos. O ASP NET Core já tem isso pronto, o HTTP logging; o trabalho foi configurá-lo:

![A configuração do HTTP logging. Código: services.AddHttpLogging(options => { // Método, caminho, query, headers, os dois corpos, // o status code e a duração. options.LoggingFields = HttpLoggingFields.All; // Uma entrada só por requisição, escrita no fim. options.CombineLogs = true; // Os corpos são cortados em 32 KB. options.RequestBodyLogLimit = 32 * 1024; options.ResponseBodyLogLimit = 32 * 1024; });](../../codigo/03/03-http-logging.png)

A linha que mais importa é a do **CombineLogs**. Sem ela, o ASP NET Core escreve uma entrada para o request e outra para a resposta, e quem investiga precisa achar as duas e casar uma com a outra. Com ela, o "A" e o "B" do título ficam **na mesma entrada**: uma busca, e a conversa inteira aparece.

E se a resposta falhar? O request continua lá. Como o HTTP logging é a primeira etapa, ele vê até o 500 de uma exceção inesperada e o 499 de um cliente que desistiu, sempre com o corpo do request que chegou. Ele só se perde se o processo morrer no meio da requisição: como a entrada combinada só é escrita no fim, ela vai junto. É o preço de ter "A" e "B" numa entrada só.

E a ordem também conta. O HTTP logging é a **primeira** etapa do pipeline (a fila de etapas, os middlewares, por onde toda requisição passa na ida e na volta):

![O HTTP logging como primeira etapa do pipeline. Código: // Primeiro do pipeline: na frente de tudo, ele vê a resposta final, // inclusive o 500 do handler de exceções e o 499 do cancelamento. app.UseHttpLogging();](../../codigo/03/03-use-http-logging.png)

Se ele viesse depois do handler de exceções, que o artigo 02 apresentou, veria a exceção passar, mas não o 500 que o cliente recebeu de fato. Na frente de todos, ele registra exatamente o que saiu pela porta.

O corpo do request vai inteiro para o log, com o **CustomerId** dentro. Parece arriscado, mas tem motivo: o time precisa saber **quem** fez cada operação para entender o que aconteceu com o cliente X. O que nunca entra são dados sensíveis, como cartões e documentos (o contrato dos Pedidos nem os tem). Se um dia entrarem, o ASP NET Core tem um ponto de extensão para mascará-los antes do log, o **IHttpLoggingInterceptor**. E os headers têm proteção de fábrica: só os de uma lista padrão (Accept, Content-Type, User-Agent...) aparecem com o valor; todos os outros saem como **[Redacted]**. Um token de autenticação, por exemplo, não vaza por descuido.

## 2. O trace id: o número do protocolo

Toda requisição ganha um **trace id**: um identificador de 32 caracteres, gerado na entrada, que acompanha a requisição por onde ela passar, inclusive nas chamadas a outros serviços. Todo log escrito durante a requisição carrega esse id. É como o número de protocolo de um atendimento: com ele, qualquer pessoa acha a história inteira.

Até aqui, esse número só aparecia no corpo das respostas de **erro** (o **traceId** do ProblemDetails, do artigo 02). Agora ele vem em **toda** resposta, num header:

![O header X-Trace-Id numa resposta: HTTP/1.1 201 Created X-Trace-Id: 12b5ec520cc2e970ad0332a16f830b4d](../../codigo/03/03-x-trace-id.png)

A sacada é para o suporte: o cliente que reclama manda o **X-Trace-Id** da resposta, e quem investiga cola esse valor na busca do Kibana (a tela que consulta o Elasticsearch). Aparecem todos os logs daquela requisição, de todos os serviços. Nada de "a que horas foi mesmo? Qual era o cliente?".

E aqui morava uma pegadinha. O jeito óbvio de escrever o header é no começo da requisição: pegou o id, escreveu, seguiu. Funciona em todas as respostas, menos na que mais importa, **a de erro**. Quando uma exceção escapa, o handler de exceções **limpa os headers** antes de escrever o 500 (ele não sabe o que já foi escrito, e prefere começar do zero). O header escrito no começo some justo quando o cliente mais precisa dele.

A solução é escrever o header no último instante, logo antes de a resposta sair, com o **OnStarting**:

![O header escrito no OnStarting. Código: string traceId = Activity.Current?.TraceId.ToHexString() ?? httpContext.TraceIdentifier; // Escrito só quando a resposta começa a sair: // depois de qualquer limpeza do handler de exceções. httpContext.Response.OnStarting(() => { httpContext.Response.Headers["X-Trace-Id"] = traceId; return Task.CompletedTask; });](../../codigo/03/03-on-starting.png)

Não ficou na teoria: a versão ingênua foi escrita primeiro, como isca, e o teste **Unexpected_Exception_Keeps_The_Trace_Id_Header** falhou, sem o header no 500. Com o **OnStarting**, passou. Um teste que você já viu falhar vale bem mais do que um que só passa.

## 3. As conversas com o Pagamento

Muitas vezes o "B" que a API respondeu veio de outro serviço: "o Pagamento devolveu 500". Para provar o que os Pedidos enviaram e o que voltou, cada chamada ao Pagamento também vira uma entrada, com os dois corpos, o status e a duração.

O lugar para isso é um **DelegatingHandler**: uma etapa no caminho de toda chamada que um **HttpClient** faz, parecida com os middlewares da API, só que na saída. Ele vê a chamada ir e a resposta voltar, sem que o código que chama o Pagamento saiba que ele existe:

![O DelegatingHandler que loga as chamadas ao Pagamento. Código: protected override async Task<HttpResponseMessage> SendAsync( HttpRequestMessage request, CancellationToken cancellationToken) { string? requestBody = await ReadBodyAsync(request.Content, ...); long startedAt = Stopwatch.GetTimestamp(); // Sem try/catch: uma exceção passa direto (veja a seção 5). HttpResponseMessage response = await base.SendAsync(request, cancellationToken); string? responseBody = await ReadBodyAsync(response.Content, ...); double elapsedMs = Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds; logger.PaymentCallCompleted((int)response.StatusCode, elapsedMs, request.Method.Method, request.RequestUri, requestBody, responseBody); return response; }](../../codigo/03/03-delegating-handler.png)

E ele é ligado ao cliente do Pagamento na configuração:

![O handler ligado ao cliente do Pagamento. Código: services.AddHttpClient<IPaymentGateway, PaymentGateway>(...) .RemoveAllLoggers() .AddHttpMessageHandler<PaymentHttpLoggingHandler>();](../../codigo/03/03-add-http-client.png)

Repare no **RemoveAllLoggers**. O **IHttpClientFactory**, que monta os **HttpClient** (artigo 01), já escreve por conta própria entradas como "Sending HTTP request...", sem os corpos. Com o nosso handler, elas virariam eco: a mesma chamada, duas vezes no log. Saíram. Esse "a mesma coisa, duas vezes" volta mais forte na seção 5.

Uma vantagem que só vai aparecer mais adiante: quando o retry chegar, ele entra nesse mesmo caminho, **por fora** do nosso handler. Cada nova tentativa vai virar uma entrada própria, e o log vai mostrar exatamente quantas vezes os Pedidos bateram na porta do Pagamento.

## 4. Os fatos de negócio

Até aqui, os logs contam a conversa técnica: o que chegou, o que saiu, o que foi perguntado ao Pagamento. Falta o que interessa ao negócio: **o pedido foi criado**, **o pedido foi pago**. São esses fatos que viram os painéis de acompanhamento: valor por hora, os 10 clientes que mais compram, pedidos presos em **Pending**. Lembrando o começo do post: são highlights para enxergar o movimento; o número oficial continua no banco.

O padrão que eu trouxe da minha experiência é simples: toda entrada começa com um **prefixo fixo** que diz em que ponto do fluxo ela foi escrita. Procurando pelo prefixo, você segue o pedido pelo sistema. Aqui, o prefixo virou o **EventName**, e as entradas são definidas com o **[LoggerMessage]**:

![O OrderPlaced definido com [LoggerMessage]. Código: [LoggerMessage( EventId = 1001, EventName = "OrderPlaced", Level = LogLevel.Information, Message = "Cliente {CustomerId} fez o pedido {OrderId} de {Total} " + "com {ItemCount} itens, em {Status}")] public static partial void OrderPlaced( this ILogger logger, Guid customerId, Guid orderId, decimal total, int itemCount, string status);](../../codigo/03/03-logger-message.png)

O **[LoggerMessage]** é um atributo (o que muita gente chama de decorator, porque ele "decora" o método), lido por um *source generator*. 

Para quem nunca esbarrou num: um source generator é um pedaço de código que roda **dentro do compilador**, durante o build. Ele lê o código que você escreveu e escreve mais código C#, que é compilado junto, como se você mesmo o tivesse digitado. Aqui, você só declara o método, com **partial** e sem corpo, e o gerador escreve o corpo. A diferença para a mágica de sempre (a reflection, que descobre as coisas com o programa já rodando) é que tudo acontece antes de o programa existir: em produção não há descoberta nenhuma, só código comum. E nada fica escondido: o código gerado aparece no Visual Studio, em **Dependencies > Analyzers**, para quem quiser ler.

Três ganhos:

- **Uma linha no handler.** Quem loga escreve **logger.OrderPlaced(...)**, e a definição (nível, texto, campos) mora numa classe própria, a **OrderLogs**. O handler continua falando de pedidos, não de logs.
- **Um nome, três usos.** O **OrderPlaced** é o filtro do painel no Kibana, o nome que a busca no código encontra e o "prefixo" que diz onde a entrada nasceu. Do painel ao código, em um passo.
- **Sem desperdício.** O código gerado confere se o nível está ligado antes de montar qualquer coisa. Se o Information estiver desligado, a mensagem nem é montada.

Se você, como eu, sempre logou com **logger.LogInformation(...)**, deve estar se perguntando: de onde veio o **logger.OrderPlaced(...)**? O **ILogger** não tem esse método.

A resposta está numa palavra da declaração: o **this** antes do primeiro parâmetro (**this ILogger logger**). Com ele, o método da classe **OrderLogs** pode ser chamado como se fosse do próprio **ILogger**. O C# chama isso de *extension method*. Na prática, quando você escreve a primeira linha abaixo, o compilador entende a segunda:

![O que você escreve e o que o compilador entende. Código: logger.OrderPlaced(order.CustomerId, ...);            // o que você escreve OrderLogs.OrderPlaced(logger, order.CustomerId, ...); // o que o compilador entende](../../codigo/03/03-extension-method.png)

E como o compilador sabe que é a **OrderLogs**? O handler não cita a **OrderLogs** em lugar nenhum: não há campo, injeção nem **using**. O compilador procura um **OrderPlaced** para o **ILogger** no namespace em que o handler está. E só acha porque o handler está dentro do namespace da **OrderLogs**:

![Os namespaces da OrderLogs e do handler. Código: namespace ResilientOrders.Application.Orders;                     // a OrderLogs namespace ResilientOrders.Application.Orders.Commands.PlaceOrder; // o handler](../../codigo/03/03-namespaces.png)

O namespace do handler começa com o da **OrderLogs**, como uma subpasta dentro de uma pasta. No C#, quem está dentro de um namespace enxerga tudo o que está nele, sem precisar de **using**.

É também por isso que o **PaymentCallCompleted** não aparece no handler: a **PaymentLogs** fica em outro namespace (**ResilientOrders.Infrastructure.Payments**), dentro de outro projeto, ao qual a camada dos pedidos não tem acesso. Nem um **using** resolveria. Cada camada só enxerga os próprios logs, e o handler de pedidos não consegue registrar, nem por engano, um "Pagamento respondeu 200".

Cada **{Placeholder}** da mensagem vira um campo próprio, aquele **attributes.Total** do começo do post. É por isso que o painel consegue somar.

Os detalhes que parecem pequenos, mas não são:

- **O fato é logado depois do commit**, ou seja, depois que o banco confirmou a gravação. Logado antes, o painel de valor por hora somaria também pedidos que nunca chegaram ao banco. O log afirma o que aconteceu, não o que se tentou fazer.
- **ItemCount é a soma das quantidades.** Duas unidades do produto A e uma do B são 3 itens, não 2. Parece óbvio, mas um **order.Items.Count** passaria em qualquer revisão e mentiria em todo painel.
- **O Total vai também na mudança de status.** O **OrderStatusChanged** (pedido pago) repete o valor, que já estava no **OrderPlaced**. Repetir parece desperdício, mas o Elasticsearch não junta duas entradas como um JOIN de banco de dados. Para somar o "total pago", o valor precisa estar na própria entrada do pagamento.
- **O Status vai nos dois eventos.** Com o **OrderId** e o **Status** em ambos, o último evento de cada pedido diz em que estado ele está. É assim que o painel dos pedidos presos em **Pending** funciona, num post mais adiante.

Para que um nome nunca se repita, cada área tem a sua faixa de **EventId**: 10 para a borda da API, 100 para os casos de uso, 1000 para os pedidos, 2000 para as chamadas ao Pagamento e 3000 para o próprio Pagamento. Hoje **todo** log escrito pelo nosso código tem nome.

## 5. Uma falha, um log

No artigo 02, ficou uma pendência: quando o Pagamento cai, o **PaymentGateway** troca a exceção (conexão recusada? timeout?) pelo erro **Payment.Unavailable**, e o motivo ficava sem registro. A solução óbvia era logar a exceção ali mesmo, antes de traduzir. Foi o que a IA que me ajuda no projeto propôs: primeiro um log em Warning, depois, numa segunda versão, em Information.

Recusei as duas, com uma pergunta: **qual o racional de gravar duas vezes?** A falha do Pagamento já tem um dono, o **LoggingDecorator**, que a registra em Warning com o código **Payment.Unavailable** (artigo 02). Um segundo log no gateway faria a mesma falha aparecer duas vezes. Um painel que conta Warnings contaria dois problemas onde houve um, e o alerta dispararia antes da hora. Mudar o nível só muda o tamanho do eco.

E o motivo? Ele não se perdeu: só estava no lugar errado. Desde o DOTNET 9, o **HttpClient** grava no **trace** (o registro de cada etapa da requisição, assunto de um post mais adiante) um campo chamado **error.type**, com o motivo da falha: conexão recusada, nome que não resolve, timeout. Quem investiga procura a requisição pelo trace id e vê três coisas: o request (o payload estava certo), o Warning (o Pagamento falhou) e, no trace, o porquê. Cada pergunta tem a sua resposta, e nenhuma aparece duas vezes.

Para a regra não se perder no próximo descuido, um teste a protege. Ele derruba o Pagamento dos três jeitos possíveis e confere que sai **um** Warning, e nenhuma outra entrada com a exceção:

![O teste que garante um Warning só. Código: warnings.Should().ContainSingle( "uma falha, um log: um painel que conta Warnings não pode " + "contar a mesma falha duas vezes");](../../codigo/03/03-um-warning.png)

## O resultado: um pedido, sete entradas, um trace id

Um **POST /api/orders** que deu certo deixa sete entradas no Elasticsearch, de dois serviços, todas com o mesmo **trace_id**:

![Um pedido, sete entradas, na ordem em que foram escritas: 1. OrderPlaced, na API, pedido gravado em Pending, 21,00, 2 itens; 2. PaymentAuthorizationCompleted, no Pagamento, cobrança aprovada; 3. RequestResponse, no Pagamento, POST /api/payments com 200; 4. PaymentCallCompleted, na API, o Pagamento respondeu 200 em 0,7 ms; 5. OrderStatusChanged, na API, de Pending para Paid; 6. RequestCompleted, na API, PlaceOrderCommand concluído em 5,8 ms; 7. RequestResponse, na API, POST /api/orders com 201. Todas com o trace id 12b5ec520cc2e970ad0332a16f830b4d](imagens/03-sete-entradas.png)

Lendo de cima para baixo, a história se conta sozinha: o pedido foi gravado como **Pending**, os Pedidos chamaram o Pagamento, o Pagamento aprovou, o pedido passou a **Paid**, o caso de uso terminou em 5,8 ms, e a API respondeu 201. Se o cliente reclamar, a resposta não depende da memória de ninguém.

No Kibana, a busca é uma linha:

![A busca pelo trace id no Kibana: trace_id : "12b5ec520cc2e970ad0332a16f830b4d"](../../codigo/03/03-busca-trace-id.png)

Colar só o valor na barra de busca também funciona. É o que aparece no Discover, a tela de busca do Kibana:

![O Discover do Kibana com a busca 12b5ec520cc2e970ad0332a16f830b4d no data view ResilientOrders: sete documentos, do mais recente para o mais antigo, com as colunas @timestamp, service.name, event_name, log.level, CustomerId, OrderId e message. As três entradas de 10:59:44.089 aparecem fora da ordem em que foram escritas](imagens/03-discover-trace-id.png)

Repare em duas coisas. A primeira: a lista está de trás para a frente, porque o Discover mostra o mais recente primeiro. A segunda: nas três entradas de 10:59:44.089, a ordem está embaralhada, e o **OrderPlaced** aparece no meio das entradas do Pagamento, embora tenha sido escrito antes delas.

O motivo é a precisão do relógio. O campo **@timestamp** guarda só milissegundos, e as três entradas aconteceram dentro do mesmo milissegundo. Para o Elasticsearch, é um empate, e no empate ele não promete ordem nenhuma. A saída está no próprio documento: o OpenTelemetry manda também o **observed_timestamp**, gravado com precisão de nanossegundos. No Discover, são dois passos:

1. Na lista de campos, à esquerda, clique no **+** ao lado de **observed_timestamp**: ele vira uma coluna.
2. Clique no cabeçalho da coluna nova e escolha a ordenação. O **@timestamp** continua como primeiro critério, e o **observed_timestamp** desempata o que caiu no mesmo milissegundo.

![O mesmo Discover, agora com a coluna observed_timestamp, em nanossegundos, e ordenado por ela como segundo critério: de baixo para cima, OrderPlaced (.089356800), PaymentAuthorizationCompleted (.089806700), RequestResponse do Pagamento (.089885300), PaymentCallCompleted, OrderStatusChanged, RequestCompleted e RequestResponse da API](imagens/03-discover-ordenado.png)

Agora as sete entradas aparecem exatamente na ordem em que foram escritas (de baixo para cima, já que o mais recente vem primeiro).

A coluna extra resolve na hora, mas é um remendo: cada pessoa que abrir o Discover precisa lembrar dela. Olhando o documento original, apareceu a causa de verdade. O **@timestamp** já chega do OpenTelemetry com nanossegundos; quem os corta é o Elasticsearch, que guarda esse campo com o tipo **date**, de precisão de milissegundos. Existe um tipo irmão, o **date_nanos**, que guarda tudo.

Depois desses prints, pedi para a IA ajustar o projeto. O projeto tem um script próprio, o **kibana-setup**, que roda toda vez que o compose sobe e deixa o Elastic e o Kibana prontos para uso (o próximo post conta tudo o que ele faz). Agora ele também declara o **@timestamp** como **date_nanos**. Quem subir o projeto do zero já recebe os logs na ordem certa, sem coluna extra nenhuma. Só os logs gravados antes do ajuste continuam em milissegundos, porque o tipo de um campo não muda num índice que já existe. Esse detalhe dos tipos, e como trocá-los, rende um post só para ele, mais adiante.

![O Discover depois do ajuste, com um pedido novo e só a coluna @timestamp: de baixo para cima, OrderPlaced (.445), PaymentAuthorizationCompleted (.446), RequestResponse do Pagamento e PaymentCallCompleted (os dois em .447), OrderStatusChanged, RequestCompleted e RequestResponse da API (os três em .449), na ordem em que foram escritos](imagens/03-discover-nanossegundos.png)

Repare que a tela continua mostrando só os milissegundos, e há dois empates: duas entradas em .447 (uma de cada serviço) e três em .449. Mesmo assim, a ordem está certa, porque a ordenação usa os nanossegundos guardados, e não o que aparece na tela.

Só um cuidado: aqui os dois serviços rodam na mesma máquina e leem o mesmo relógio. Em máquinas diferentes, cada relógio tem a sua pequena diferença, e nem os nanossegundos garantem a ordem entre serviços. A ordem confiável de quem chamou quem vem do trace, assunto de um post mais adiante.

## Armadilhas e limites

- **Logar corpos custa espaço.** Cada requisição guarda dois JSONs. Para os pedidos deste projeto, é pouco; numa API que recebe arquivos ou listas enormes, o limite de 32 KB e o custo de armazenamento precisam ser pensados com calma.
- **A entrada combinada só existe no fim.** Se o processo morrer no meio de uma requisição (o container foi derrubado, faltou memória), o request daquela requisição não fica registrado. Sem o **CombineLogs**, ele seria gravado na chegada; preferimos a busca única do dia a dia a uma garantia para um caso raro.
- **Dados sensíveis exigem disciplina.** O log guarda o que o contrato traz. No dia em que um campo sensível entrar no contrato, alguém precisa lembrar de mascará-lo. O **IHttpLoggingInterceptor** resolve, mas só se for usado.
- **Logado depois do commit, há uma janela.** Se o processo morrer entre o commit e o log, o pedido existe no banco, mas não no painel. É raro, e é o preço de nunca afirmar o que não aconteceu. É também mais um motivo para tratar os painéis como highlights: quando o número precisa ser exato, ele vem do banco.
- **Contar logs não é o único jeito de medir.** Para números agregados (pedidos por minuto, latência), as métricas do OpenTelemetry seriam o caminho mais "correto". Começamos pelos logs porque eles respondem às duas perguntas: quanto (contando as entradas) e qual (abrindo cada uma).
- **Um nome que não é nosso.** O HTTP logging do ASP NET Core grava as entradas com o **EventName** fixo **RequestResponseLog**, sem opção para mudar. Ele foi renomeado para **RequestResponse** no caminho até o Elasticsearch, e o como fica para o próximo post.

## O que vem pela frente

Os logs estão sendo escritos, mas até aqui só aparecem no console. No próximo post, eles chegam ao Kibana: como montar o Elastic Stack no Docker Compose, peça por peça, para quem (como eu) sempre teve um time de DevOps cuidando disso.

## Links

- Repositório: https://github.com/camilopedroso/ResilientOrders
- HTTP logging e o X-Trace-Id: https://github.com/camilopedroso/ResilientOrders/commit/9f983e791e2e9c0952894832384b64c7500cb3bf
- As chamadas ao Pagamento: https://github.com/camilopedroso/ResilientOrders/commit/ee84abace9eda351f75823647c098fa3497f9a86
- Os fatos de negócio: https://github.com/camilopedroso/ResilientOrders/commit/f4fc76e8bd77b95fc0aa14a6cda02c1bbf50876a
- Um nome para cada log: https://github.com/camilopedroso/ResilientOrders/commit/8f88c8f741d7ec4810bcea6a4c17b1300252f30f

E você, **quando um cliente diz que a API respondeu errado, quanto tempo leva para achar a requisição?** Conta nos comentários.
