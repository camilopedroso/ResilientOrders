# O Serviço de Pagamento caiu, e o cliente recebeu um stack trace

![O Serviço de Pagamento caiu, e o cliente recebeu um stack trace: antes, um 500 com os detalhes internos; depois, um 503 com o código Payment.Unavailable](imagens/02-capa.png)

No artigo anterior, os Pedidos chamaram o Pagamento sem nenhuma proteção, e a gente viu o estrago. Um dos piores momentos: com o Pagamento fora do ar, o cliente recebia um 500 com o stack trace inteiro no corpo da resposta. O Pagamento tinha avisado "estou indisponível, tente depois" (um 503), e esse aviso se perdia no caminho.

Neste passo, o assunto é a **falha controlada**. Ainda não dá para impedir o Pagamento de cair (isso nem está nas nossas mãos). O que dá para fazer é decidir **como** os Pedidos falham: com uma resposta que diz o que aconteceu, sem revelar nada interno, e que um programa consegue entender.

## Erro esperado e erro inesperado

A ideia central do passo é separar dois tipos de falha:

- **Esperada:** algo que faz parte da vida do serviço. Um pedido sem itens, um id que não existe, o Pagamento fora do ar. Volta como um valor (o **Result** com a lista de erros, que a série usa desde o passo 0), e a API sabe exatamente que status responder.
- **Inesperada:** um bug, uma situação que ninguém previu. Vira exceção, sobe até a API e é tratada num lugar só.

A pergunta que decide de que lado cada coisa fica é: **quem chamou pode fazer algo a respeito?** Com o Pagamento fora do ar, pode: tentar mais tarde. Com um bug nos Pedidos, não pode fazer nada além de avisar alguém.

## Como um erro nasce

Tudo começa no **Error**, a ficha de uma falha: o que deu errado, num formato que tanto uma pessoa quanto outro sistema entendem. No código, é um record (um tipo feito só para carregar dados, que não muda depois de criado):

![O record Error. Código: public sealed record Error( string Code,           // "Order.NoItems": estável, para programas string Description,    // "O pedido precisa de pelo menos um item." ErrorType Type,        // Validation, NotFound, Unavailable... string? Field = null); // "Items[1].Quantity", nos erros de validação](../../codigo/02/02-erro.png)

Cada **Error** tem endereço fixo num catálogo, a classe **Errors**, dividida por área. É a tabela de códigos de erro que todo sistema acaba tendo numa planilha, só que dentro do próprio código:

![O erro Payment.Unavailable no catálogo de erros. Código: public static class Payments { public static Error Unavailable => Error.Unavailable( code: "Payment.Unavailable", description: "O serviço de pagamento está indisponível. " + "Tente novamente mais tarde."); }](../../codigo/02/02-pagamento-indisponivel.png)

(Repare no **+** da descrição: ele volta no fim do artigo.)

Parece só organização, mas há três sacadas aí:

- **O código existe num lugar só.** Ninguém digita "Payment.Unavailable" à mão: escreve **Errors.Payments.Unavailable**, e um erro de digitação vira erro de compilação, e não um código errado em produção.
- **O tipo vem da fábrica.** O **Error.Unavailable** é um método de fábrica estático (*static factory method*): no lugar do construtor, um método com nome claro cria o objeto e já define o tipo. Ninguém precisa lembrar qual status combina com qual erro.
- **O status é decidido na borda.** As regras de negócio dizem **o que** deu errado; só a API, que conversa com o mundo de fora, decide **como** responder. Se amanhã os pedidos chegarem por uma fila de mensagens, e não por HTTP, as regras não mudam uma vírgula.

Para quem não lida com HTTP todo dia: o status é o número que resume a resposta. 400 quer dizer "você mandou algo errado"; 404, "não encontrei"; 503, "estou sem condições agora, tente mais tarde"; 500, "o problema é nosso". A tradução do tipo no status fica num **switch** só, então mudar o status de um tipo de erro é mexer em exatamente uma linha:

![A tradução do tipo de erro em status HTTP. Código: int statusCode = error.Type switch { ErrorType.Validation => StatusCodes.Status400BadRequest, ErrorType.NotFound => StatusCodes.Status404NotFound, ErrorType.Conflict => StatusCodes.Status409Conflict, // ... 401 e 403 ... ErrorType.Unavailable => StatusCodes.Status503ServiceUnavailable, _ => StatusCodes.Status500InternalServerError };](../../codigo/02/02-status-code.png)

E o erro viaja até a resposta como um valor comum, devolvido com **return**. Uma exceção é um alarme: interrompe o código no meio, e olhando a assinatura de um método ninguém sabe que alarmes ele pode disparar. O **Result** é um envelope que sempre volta, com o valor ou com a lista de erros. O **Order.Create** devolve todos os erros de uma vez (o cliente corrige tudo numa ida só, em vez de descobrir um erro por tentativa), e o handler, a classe que executa o caso de uso, só repassa:

![O handler devolvendo o erro como um valor comum. Código: Result<Order> orderResult = Order.Create(request.CustomerId, items); if (orderResult.IsError) { return Result<OrderDto>.Failure(orderResult.Errors); }](../../codigo/02/02-resultado-handler.png)

No fim, o controller, a porta de entrada da API, abre o envelope: ou responde com o pedido criado, ou com o problema. Nenhum **throw**, nenhum **catch**: o caminho do erro fica visível de ponta a ponta.

## 1. Um formato só, com códigos estáveis

Toda resposta de erro da API já era um ProblemDetails, o formato padrão do ASP NET Core para erros (RFC 9457). Agora ela ganha também a extensão **errorCodes**:

![A resposta de erro com errorCodes. Código: { "title": "O serviço de pagamento está indisponível. Tente novamente mais tarde.", "status": 503, "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-...", "errorCodes": [ "Payment.Unavailable" ] }](../../codigo/02/02-resposta-503.png)

Por que um código, se o título já explica? Porque o título é para pessoas, e o código é para programas. O título pode mudar amanhã numa revisão de texto ou numa tradução, e um cliente que compara frases em português quebra junto. O **Payment.Unavailable** não muda.

A parte interessante foi como o código chega ao corpo. Ela funciona em dois tempos, porque **quem conhece os erros não é quem monta a resposta**:

![Os dois tempos do errorCodes. Código: // 1º tempo, no controller: guarda os erros desta requisição. ProblemErrorCodes.Remember(HttpContext, errors); // 2º tempo, registrado uma vez: o ASP.NET Core chama este gancho // toda vez que monta um ProblemDetails. services.AddProblemDetails(options => options.CustomizeProblemDetails = ProblemErrorCodes.AddTo);](../../codigo/02/02-dois-tempos.png)

O controller conhece os erros, mas quem escreve o JSON é o ASP NET Core, mais tarde. O recado vai pelo **HttpContext.Items**, um dicionário que vive só durante a requisição: o **Remember** guarda os erros ali, e o **AddTo** os lê quando o corpo é montado. E o **CustomizeProblemDetails** é um gancho único: os controllers passam por ele, e o handler de exceções, que vem a seguir, também. Um formato, um lugar.

## 2. A última rede de segurança

Para os erros inesperados, entrou um handler global de exceções (**IExceptionHandler**, ligado pelo **UseExceptionHandler**). Toda exceção que escapa vira um 500 com o código **General.Unexpected** e o título "Ocorreu um erro inesperado.". Sem mensagem da exceção, sem stack trace, em qualquer ambiente.

Para investigar, o corpo traz o **traceId**. A exceção é logada **uma vez só** (já vi serem logadas várias vezes), em Error, com o stack trace completo, e quem precisa entender o que houve procura esse id no log. O cliente nunca vê nomes de tabelas, endereços internos ou versões de bibliotecas.

## 3. O cliente desistiu: 499

**Nem toda exceção é um erro** (disse isso N vezes em minha vida!). Quando o cliente fecha a conexão no meio da requisição, o ASP NET Core cancela o **CancellationToken** que os Pedidos repassam ao banco e ao Pagamento, e isso chega como **OperationCanceledException**. Tratar como 500 seria acusar a API de uma falha que não foi dela, e encher o painel (e/ou logs) de erros com gente que só apertou F5.

O código para isso é o 499 (*client closed request*, criado pelo nginx). E aqui veio uma descoberta: o **UseExceptionHandler** já responde 499 sozinho nesse caso, mas loga só em Debug, que não aparece com a configuração padrão. Por isso entrou um middleware pequeno, logo depois dele, que loga o cancelamento em Information.

E tem uma pegadinha: o timeout do **HttpClient** lança a mesma exceção. Por isso o middleware não olha só o tipo, olha **quem** cancelou:

![O filtro que separa o cancelamento pelo cliente. Código: catch (OperationCanceledException) when (httpContext.RequestAborted.IsCancellationRequested)](../../codigo/02/02-cancelamento.png)

Se o token da requisição foi cancelado, quem desistiu foi o cliente: 499. Se não foi, quem desistiu foi a própria API, esperando alguém, e isso é uma falha de verdade.

## 4. O Pagamento fora do ar vira 503

Por fim, o caso que motivou o passo. O **PaymentGateway**, a classe que chama o Pagamento, agora traduz três situações no erro esperado **Payment.Unavailable**, que a API responde como 503:

- o Pagamento nem respondeu (conexão recusada, nome que não resolve);
- respondeu com qualquer 5xx;
- demorou até estourar o timeout do **HttpClient** (aquela mesma pegadinha: a exceção conta como timeout só quando o token de quem chamou **não** foi cancelado).

O handler só repassa o erro. A assinatura conta a história: o **AuthorizeAsync** agora devolve **Result&lt;Success&gt;**, e quem lê o código sabe que a chamada pode falhar sem precisar abrir a implementação.

Você pode ter notado que um 4xx do Pagamento **não** virou 503. É de propósito: um 400 do Pagamento quer dizer que os Pedidos mandaram algo errado, ou seja, um bug nosso. Responder 503 diria ao cliente "tente mais tarde", e tentar de novo não conserta bug nenhum. Esse continua 500.

## Cada falha, um log só

O log é o diário de bordo do serviço, e cada linha tem um nível: **Information** (tudo certo), **Warning** (saiu do normal, mas foi tratado) e **Error** (alguém precisa olhar). Dele saem os painéis e os alertas que acordam alguém de madrugada, então ele precisa dizer a verdade: nem menos, nem mais.

Você pode ter notado que nenhum handler nem decorator captura exceções. É de propósito: se cada camada tratasse e relogasse, a mesma falha apareceria três vezes no log (como eu vinha dizendo...), cada vez com um pedaço da história. Todas sobem até a API e são logadas uma vez só, com a história inteira.

O padrão que eu quis evitar é este, repetido no gateway, no handler e no controller:

![O padrão evitado: logar e relançar em cada camada. Código: catch (Exception ex) { logger.LogError(ex, "Erro ao autorizar o pagamento"); throw; }](../../codigo/02/02-log-repetido.png)

Uma falha vira três entradas de Error, os painéis contam três erros, e o alerta dispara antes da hora. Aqui, cada tipo de falha tem um dono, que registra uma vez, no nível certo:

- **Falha esperada:** o **LoggingDecorator**, uma camada que embrulha todo caso de uso, registra em **Warning** o nome, o tempo e os códigos dos erros (as descrições ficam de fora, porque podem repetir dados pessoais). Warning, e não Error, porque a API fez o que devia.
- **Falha inesperada:** o **GlobalExceptionHandler** registra em **Error**, com o stack trace (o caminho exato pelo código até a falha).
- **Cancelamento pelo cliente:** o **ClientCancellationMiddleware** (uma etapa por onde toda requisição passa) registra em **Information**.

A sacada é que ninguém precisa lembrar de logar: os três donos ficam no caminho de **toda** requisição, e quem escrever um caso de uso novo amanhã ganha os logs certos sem escrever uma linha de log. E o "uma vez só" vem do que **não** está no código: o decorator não tem **try/catch** e deixa a exceção subir. O único **catch** fora da API é o do **PaymentGateway**, que captura para **traduzir** em **Payment.Unavailable**, não para logar.

O DOTNET 10 ajudou: até o DOTNET 9, o **UseExceptionHandler** registrava a exceção por conta própria, mesmo depois que o nosso handler tinha cuidado dela. Agora ele fica quieto quando o handler avisa "esta eu tratei", e os testes conferem que sai uma entrada só.

No fim, o nível diz quanta atenção cada falha merece: um 500 em Error é alguém precisando olhar; um 503 em Warning, uma dependência com problema; um 499 em Information, só um cliente impaciente. Para o negócio, isso é um painel confiável: quando os erros sobem, é problema de verdade, e não eco do mesmo problema.

## O resultado

![Antes e depois do passo 2: com o Pagamento fora do ar, de 500 com stack trace para 503 Payment.Unavailable; com o Pagamento travado, de 500 depois de 100 s para 503 depois de 100 s; numa exceção inesperada, de 500 com stack trace para 500 General.Unexpected com traceId; com o cliente desistindo, 499 com log Information](imagens/02-antes-e-depois.png)

O teste que no passo 1 se chamava **PlaceOrder_Returns_A_Raw_500_When_The_Payment_Fails** agora se chama **PlaceOrder_Returns_503_When_The_Payment_Is_Unavailable** e confere o título e o **errorCodes**. Os testes que descrevem o estrago mudam junto com a decisão que resolve uma parte dele, como prometido. O roteiro para ver com os próprios olhos está na seção 4 do **_requests/orders.rest**.

## Armadilhas e limites

- **O pedido continua preso em Pending.** É de propósito: a falha agora é controlada, mas o estrago silencioso do artigo anterior continua lá. Ele é assunto da idempotência, do outbox e da saga, mais adiante.
- **O 503 do Pagamento travado ainda chega depois de 100 segundos.** A resposta ficou certa, mas continua tarde. Isso é com o timeout, também mais adiante.
- **503 é um convite a tentar de novo.** Se mil clientes aceitarem o convite ao mesmo tempo, o Pagamento que estava voltando cai de novo. O retry com espera crescente e o circuit breaker cuidarão disso no futuro.
- **O motivo da falha se perdeu.** O **PaymentGateway** troca a exceção (conexão recusada? timeout?) pelo erro, e hoje esse motivo não vai para o log. Fica para quando for finalizar a observabilidade.
- **Os erros do próprio framework ficaram de fora.** Um 404 de rota ou um JSON malformado seguem no formato padrão do ASP NET Core, sem **errorCodes**. Padronizá-los deixaria a API mais redonda, **mas não ensina nada de resiliência**.

## Um detalhe da revisão

A descrição do **Payment.Unavailable** é longa, e na revisão tentei trocar a concatenação por um raw string literal (o **"""** do C# 11), que parecia mais limpo. Voltei atrás: ele guarda as quebras de linha do código-fonte, e o título do 503 sairia com um **\n** no meio. E o **+** entre dois literais, que eu queria evitar, não custa nada: o compilador junta tudo numa constante só, sem string intermediária. Às vezes a versão "feia" é a certa.

## O que vem pela frente

O próximo passo é a **observabilidade**: OpenTelemetry e Elastic Stack, com logs estruturados, traces e o histórico de latência. Vem cedo de propósito: daqui para a frente, cada padrão de resiliência vai aparecer nos gráficos, e não só nos testes.

## Links

- Repositório: https://github.com/camilopedroso/ResilientOrders
- Commit que fecha o código do passo 2: https://github.com/camilopedroso/ResilientOrders/commit/c7ff96904fcfa83ac96b36b2f39e939996e325d7

E você, **como a sua API responde quando uma dependência cai?** Um 500 genérico, um 503, ou um código que o cliente entende? Conta nos comentários.
