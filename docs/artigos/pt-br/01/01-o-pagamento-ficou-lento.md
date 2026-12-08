# O Pagamento ficou lento, e os Pedidos ficaram lentos juntos

![O Pagamento ficou lento, e os Pedidos ficaram lentos juntos: o Cliente chama os Pedidos, que esperam pelo Pagamento lento, fora do ar ou travado, até o timeout padrão de 100 segundos](imagens/01-capa.png)

No artigo anterior, montei o esqueleto de um microsserviço de Pedidos e prometi que o próximo passo seria provocar o problema. Promessa cumprida: agora os Pedidos chamam um serviço de Pagamento sem nenhuma proteção, e neste artigo a gente vê o que acontece quando esse vizinho tem um dia ruim. Spoiler: não é bonito.

## Um vizinho instável, de propósito

Primeiro, eu precisava de um Pagamento que falhasse quando eu mandasse. O serviço de pagamento é uma API mínima, separada, com um endpoint para autorizar pagamentos e outro, **PUT /api/simulation**, que muda o comportamento com o serviço no ar: latência, taxa de erro e "fora do ar".

![A requisição que deixa o Pagamento 5 segundos mais lento. Código: PUT /api/simulation { "latencyMs": 5000 }](../../codigo/01/01-simulacao-latencia.png)

Esse serviço me ensinou uma coisa nova: o campo que guarda a simulação atual é **volatile**, e eu nunca tinha usado. Cada requisição de pagamento lê esse campo, e o PUT o troca, em threads diferentes e sem lock. O **volatile** faz toda leitura ir de fato à memória e garante que nenhuma thread enxergue a referência nova antes de o objeto estar completo. Aqui ele basta porque a simulação é um record imutável, trocado por inteiro: não existe "ler, mudar e gravar". Num **contador++**, não bastaria. Aí o caminho seria **Interlocked** ou **lock**.

## Os Pedidos chamam o Pagamento

O registro de um pedido ficou assim:

1. grava o pedido como **Pending**;
2. chama o Pagamento;
3. marca o pedido como **Paid** e grava de novo.

A chamada é a mais simples possível: um POST e um **EnsureSuccessStatusCode()**. Sem timeout próprio, sem retry, sem tratamento de erro. De propósito.

Simples, mas não ingênua: o **HttpClient** vem do **IHttpClientFactory**, que existe para fugir de duas armadilhas clássicas: criar um **new HttpClient()** a cada chamada abre conexões novas toda vez, e, sob carga, as portas acabam (o famoso *socket exhaustion*). Usar um único **HttpClient** para sempre resolve isso, mas ele nunca mais consulta o DNS: se o serviço mudar de endereço, o cliente segue batendo no IP antigo. A factory guarda as conexões num pool e renova o handler a cada 2 minutos, e assim escapa das duas.

Confesso que esse trecho mexeu comigo. Se a memória não me engana, em TODAS as empresas em que trabalhei, o "client" que chamava a API criava o próprio **new HttpClient()** lá dentro. Teríamos nos beneficiado muito disso.

E tem um bônus: a factory monta um pipeline de handlers, como os middlewares do ASP NET Core. É ali que o retry e o circuit breaker vão entrar mais adiante, sem mudar uma linha da chamada.

## O estrago

Com tudo rodando no Docker Compose, mudei a simulação e registrei pedidos:

![O que o POST /api/orders fez em cada cenário do Pagamento: saudável, 201 com o pedido Paid; lento (5 s), 201, mas em 5,25 s; fora do ar, 500, e o pedido preso em Pending; travado, 500 depois de exatos 100 s](imagens/01-medicoes.png)

**Lento:** os Pedidos herdam a lentidão inteira, e quem os chamou não faz ideia de que o problema está em outro lugar.

**Travado:** os Pedidos esperaram 100 segundos, o timeout padrão do **HttpClient**, e só então desistiram:

![A exceção nos Pedidos depois de 100 segundos: TaskCanceledException: The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing.](../../codigo/01/01-timeout-100s.png)

Cem segundos é uma eternidade. Nenhum usuário espera tudo isso: ele aperta F5, e cada nova tentativa é mais uma chamada pendurada no Pagamento.

**Fora do ar:** o Pagamento respondeu 503 ("indisponível, tente depois"), e essa informação se perdeu no caminho: o cliente recebe um 500 genérico. Em Development é ainda pior, porque o corpo traz o stack trace inteiro. Em produção, viria vazio, o que também não ajuda ninguém.

E o pior estrago é o silencioso.

![O estrago silencioso: na primeira tentativa, o pedido A é gravado como Pending e o Pagamento fora do ar faz o cliente receber um 500; na segunda, o pedido B é gravado e pago; no banco, o pedido A fica em Pending para sempre](imagens/01-estrago.png)

O pedido foi gravado como **Pending** antes da chamada e ficou assim. Se o cliente tentar de novo quando o Pagamento voltar, nasce um segundo pedido, pago, e o primeiro fica em **Pending** para sempre. Escrevi um teste que faz exatamente isso e confere o banco: **Pending**, depois **Paid**. Esses testes descrevem o estrago de hoje, e cada passo que resolver uma parte dele vai mudar o teste correspondente junto com a decisão. Se quiser ver com os próprios olhos, o roteiro está no **_requests/orders.rest** do repositório, na seção 4.

## O teste de arquitetura me pegou

Este foi o meu momento favorito do passo! Ao acrescentar o status, a primeira versão colocou o enum **OrderStatus**, do domínio, no DTO de leitura. Compilou, e todos os testes de comportamento passaram. O de arquitetura, não:

![A falha do teste de arquitetura: Api_Should_Not_Use_Domain_Entities_Or_Data_Access [FAIL] Expected result.IsSuccessful to be True because a API trabalha com read models e contratos; as entidades ficam na Application. Violações: ResilientOrders.Api.Common.Mapping.OrderMappings](../../codigo/01/01-teste-arquitetura.png)

A API tinha passado a depender do agregado por um caminho que ninguém veria numa revisão rápida. Corrigi o código, não o teste: o status sai da Application como texto. É exatamente para isso que esses testes existem.

**Meu primeiro conselho nessa jornada: crie testes de arquitetura! Nunca mais deixarei de criar esses testes.**

## Você pode ter notado...

...que as tabelas só têm as chaves primárias, nenhum índice a mais. É de propósito: cada índice existe porque alguma consulta o usa, e hoje todas as consultas buscam pelo id. A chave de **order_items** é **(order_id, line_number)**. Como ela começa pelo pedido, já serve de índice da chave estrangeira (um esquecimento clássico que aqui não acontece) e ainda entrega os itens na ordem em que foram enviados.

**customer_id** e **status** ficam sem índice porque nada os consulta, e índice sem consulta é só custo em cada escrita. Quando precisar, um índice parcial (**WHERE status = 'Pending'**, o *filtered index* do SQL Server) resolve com pouco. O primeiro índice pensado de propósito chega com o outbox, mais adiante na série.

## O que vem pela frente

O próximo passo é a **falha controlada**: respostas de erro padronizadas, com códigos estáveis, e um handler global de exceções. O 503 do Pagamento deixa de virar um 500 mudo, e o stack trace sai do corpo da resposta de vez.

## Links

- Repositório: https://github.com/camilopedroso/ResilientOrders
- Commit que fecha o passo 1: https://github.com/camilopedroso/ResilientOrders/commit/166434003a5b7fe7b8ae62651688ce9747ab5560

E aí, **você já encontrou um new HttpClient() por chamada em produção?** Ou um serviço esperando 100 segundos por outro? Conta nos comentários.
