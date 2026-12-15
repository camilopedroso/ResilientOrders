#!/bin/sh
# =============================================================================
#  kibana-setup: prepara o Kibana para quem o abre pela primeira vez
# =============================================================================
#  Roda uma vez a cada "docker compose up", no serviço kibana-setup, e
#  termina. Pode rodar quantas vezes for preciso: cada chamada grava o mesmo
#  resultado por cima do anterior.
#
#  O que ele faz, pela API do Elasticsearch:
#    0. Declara os valores em dinheiro (Total e Amount) como número nos
#       logs, antes de os painéis precisarem somá-los, todo número com casas
#       decimais como double, e o @timestamp com nanossegundos, para os
#       logs saírem na ordem em que foram escritos.
#    0.0.1 Declara Total e Amount como número também nos traces, antes do
#          primeiro span com dinheiro.
#    0.1 Cria o transform do último status de cada pedido: um índice com
#        uma linha por pedido, base do painel "pedidos presos em Pending".
#  E, pela API do Kibana:
#    1. Cria o data view "ResilientOrders", que olha só os logs da aplicação
#       (o data stream logs-resilientorders.otel-default, separado pelo
#       coletor; veja observability/edot-collector.yml).
#    2. Faz dele o data view padrão: o Discover já abre nele.
#    3. Escolhe as colunas que o Discover mostra quando abre: o serviço, o
#       nome do evento, o nível, o cliente, o pedido e a mensagem. E
#       deixa os números no formato brasileiro (R$ 2.176,50).
#    4. Cria (ou atualiza) os dashboards de observability/dashboards/.
# =============================================================================
set -eu

KIBANA_URL="${KIBANA_URL:-http://kibana:5601}"
ELASTICSEARCH_URL="${ELASTICSEARCH_URL:-http://elasticsearch:9200}"
DATA_VIEW_ID="resilient-orders"
DATA_STREAM="logs-resilientorders.otel-default"
ORDER_STATUS="resilientorders-order-status"

# O Kibana leva um ou dois minutos para subir. O depends_on do compose só
# espera o container começar; aqui se espera a API responder de fato.
echo "Esperando o Kibana em $KIBANA_URL..."
until curl -fs "$KIBANA_URL/api/status" | grep -q '"level":"available"'; do
  sleep 5
done

# kbn-xsrf: o Kibana recusa escrita pela API sem este header (proteção
# contra CSRF; o valor não importa).
# Uso: post <caminho> [argumentos extras do curl...]
post() {
  path="$1"
  shift
  curl -fsS -X POST "$KIBANA_URL$path" \
    -H "kbn-xsrf: true" \
    -H "Content-Type: application/json" \
    "$@" -o /dev/null
}

# Uso: es <método> <caminho> [argumentos extras do curl...]
es() {
  method="$1"
  path="$2"
  shift 2
  curl -fsS -X "$method" "$ELASTICSEARCH_URL$path" \
    -H "Content-Type: application/json" \
    "$@"
}

# Cria um índice novo (rollover) em cada data stream do padrão cujo índice
# de escrita não tem a regra pedida (money_as_double ou decimals_as_double;
# veja o passo 0); com "timestamp", também naquele cujo @timestamp ainda é
# date, e não date_nanos.
# Procura a regra, e não o tipo do campo: num índice que nasceu antes da
# regra, o Total pode ainda nem existir, e o primeiro que chegasse
# nasceria float ou keyword.
# Nos logs, a regra procurada é a mais nova (decimals_as_double): o índice
# que a tem também tem a do dinheiro, que vem no mesmo componente.
# Só o índice de escrita (o último da lista) importa: os antigos continuam
# como estão, e olhá-los faria cada execução criar mais um índice.
# Uso: rollover_sem_regra <padrão dos data streams> <regra> [timestamp]
rollover_sem_regra() {
  for stream in $(es GET "/_data_stream/$1?filter_path=data_streams.name" \
    2>/dev/null | grep -o '"name":"[^"]*"' | cut -d '"' -f 4 || true); do
    index=$(es GET "/_data_stream/$stream" \
      | grep -o '"index_name":"[^"]*"' | tail -n 1 | cut -d '"' -f 4)
    if ! es GET "/$index/_mapping" | grep -q "\"$2\"" \
      || { [ "${3:-}" = timestamp ] \
        && es GET "/$index/_mapping/field/@timestamp" \
          | grep -q '"type":"date"'; }; then
      echo "Criando um índice novo para $stream (rollover)..."
      es POST "/$stream/_rollover" -o /dev/null
    fi
  done
}

# 0. Total e Amount como double.
# Por quê: o coletor já os converte de texto para número (veja
# transform/numbers em observability/edot-collector.yml), mas, sem um
# mapeamento declarado, o Elasticsearch escolhe o tipo pelo primeiro valor
# que vê, e um número com casas decimais vira float: só uns 7 dígitos de
# precisão, pouco para dinheiro. O double guarda 15.
# Como: o template dos logs do OpenTelemetry (logs-otel@template, da
# própria Elastic) inclui um componente "logs-otel@custom", que existe para
# isto: personalizar sem mexer no template. Ele vale para todo data stream
# logs-*.otel-*, mas só toca estes dois campos.
# Por que um dynamic template (uma regra aplicada quando o campo aparece) e
# não o campo declarado em "properties": declarar attributes.Total exige
# redefinir o objeto "attributes", e a redefinição apaga o que os outros
# componentes declaram dentro dele (o Elasticsearch recusa o template). A
# regra não mexe no objeto: o campo continua atendendo também pelo nome
# curto (Total, e não só attributes.Total).
#
# E todo outro número com casas decimais em attributes (durações em ms,
# segundos fora do ar) também como double.
# Por quê: sem a regra, eles viram float. Para uma duração, os 7 dígitos
# bastam, mas o valor aparece com resíduo (o log diz "36.1 s", e o campo
# chegava como 36.099998474121094), e um filtro de igualdade não o acha.
# O risco maior é mudar o tipo depois: com o campo float num índice e
# double no seguinte, o ES|QL recusa uma consulta que pegue os dois
# ("incompatible types"), e os painéis quebram no período da mistura.
# Melhor um tipo só, desde o começo, para todo campo que vier.
# Como: match_mapping_type "double" é o tipo que o Elasticsearch deduz de
# um número com casas decimais; a regra troca o float que viria pelo
# double. Vale para campos que ainda nem existem: um log novo com um campo
# decimal já nasce certo. O dinheiro fica na regra própria, acima, que
# vem primeiro e documenta o caso que deu origem a tudo isto.
#
# E o @timestamp com nanossegundos (date_nanos).
# Por quê: o OpenTelemetry manda o horário de cada log com nanossegundos,
# mas o tipo padrão, date, guarda só milissegundos. Os logs de uma
# requisição costumam cair no mesmo milissegundo, e num empate o
# Elasticsearch não garante ordem: no Discover, o OrderPlaced aparecia no
# meio dos logs do Pagamento, embora tivesse sido escrito antes deles.
# Para que serve: com os nanossegundos, ordenar pelo @timestamp mostra os
# logs na ordem em que foram escritos, sem precisar do observed_timestamp
# (que o OpenTelemetry também manda com nanossegundos, mas que os erros do
# APM não têm).
# Aqui "properties" pode ser usado: o @timestamp fica fora do objeto
# attributes.
echo "Declarando os números decimais como double e o @timestamp em ns..."
es PUT /_component_template/logs-otel@custom -o /dev/null -d '{
  "template": {
    "mappings": {
      "properties": {
        "@timestamp": { "type": "date_nanos" }
      },
      "dynamic_templates": [
        {
          "money_as_double": {
            "path_match": ["attributes.Total", "attributes.Amount"],
            "mapping": { "type": "double" }
          }
        },
        {
          "decimals_as_double": {
            "path_match": "attributes.*",
            "match_mapping_type": "double",
            "mapping": { "type": "double" }
          }
        }
      ]
    }
  },
  "_meta": {
    "description": "ResilientOrders: números como double, @timestamp em ns"
  }
}'

# O template só vale para índices novos: o tipo de um campo nunca muda num
# índice que já existe. Se um data stream de logs já existe sem a regra do
# double ou sem os nanossegundos (a aplicação mandou logs antes de este
# script rodar, ou o volume é de antes desta configuração), um rollover
# cria o índice novo, já com os tipos certos, e os logs seguintes vão para
# ele. Os logs antigos continuam no índice antigo, como estavam (os painéis
# usam TO_DOUBLE para ler os dois juntos; veja
# observability/dashboards/tecnico.json).
# Todos os data streams logs-*.otel-*, e não só o da aplicação: os eventos
# dos spans (Activity.AddEvent) viram documentos de log, e os que não são
# erros caem em logs-generic.otel-default (veja transform/apm-errors em
# observability/edot-collector.yml). Um evento com dinheiro que chegasse
# antes de este script rodar criaria lá o Total como float.
rollover_sem_regra "logs-*.otel-*" decimals_as_double timestamp

# 0.0.1 Total e Amount como double também nos traces.
# Por quê: hoje os spans vêm só da instrumentação automática, sem dinheiro
# neles. Mas o primeiro Activity.SetTag("Total", ...) mandaria o decimal
# como texto, e o traces-*.otel-* o mapearia como keyword, a mesma
# armadilha dos logs. O coletor já converte (transform/numbers, nas regras
# de span e spanevent); esta é a mesma regra money_as_double, no componente
# que o template dos traces (traces-otel@template) reserva para isto.
# Só a regra do dinheiro: o @timestamp dos traces fica como a Elastic o
# definiu, porque a ordem dos spans vem da árvore do trace, e não do
# horário.
# Só os atributos do span: os eventos do span (Activity.AddEvent) não
# ficam no documento do trace. O exportador os grava como documentos à
# parte, nos logs-*.otel-*, com os atributos em attributes, e lá a regra
# do logs-otel@custom (acima) já vale para eles.
echo "Declarando Total e Amount como double nos traces..."
es PUT /_component_template/traces-otel@custom -o /dev/null -d '{
  "template": {
    "mappings": {
      "dynamic_templates": [
        {
          "money_as_double": {
            "path_match": ["attributes.Total", "attributes.Amount"],
            "mapping": { "type": "double" }
          }
        }
      ]
    }
  },
  "_meta": {
    "description": "ResilientOrders: dinheiro como double nos traces"
  }
}'

# Como nos logs, a regra só vale para índices novos. E aqui o caso é comum:
# a API manda traces logo ao subir, antes de este script rodar (ele espera
# o Kibana), e o Elasticsearch cria o data stream sem a regra. O rollover
# não tem nada a migrar: o índice antigo ainda não tem campo de dinheiro.
rollover_sem_regra "traces-*.otel-*" money_as_double

# 0.1 O último status de cada pedido.
# Por quê: cada pedido deixa vários logs (OrderPlaced com Pending, depois
# OrderStatusChanged com Paid), e o Elasticsearch não junta entradas. A
# pergunta "quais pedidos estão em Pending agora?" não se responde olhando
# os logs um a um: um pedido pago também tem um log com Pending.
# Como: um transform "latest" lê os dois eventos, agrupa por OrderId e
# guarda no índice resilientorders-order-status só o log mais recente de
# cada pedido (o de maior @timestamp), inteiro. Uma linha por pedido, com o
# Status atual.
# Contínuo: a cada "frequency", ele procura logs novos e atualiza as linhas
# dos pedidos que mudaram. O "delay" dá tempo aos logs atrasados (o coletor
# junta os logs em lotes antes de gravar).
# Para que serve: o painel "pedidos presos em Pending" (passo 3.7) filtra
# Status = Pending com @timestamp mais antigo que o limite (1 minuto na
# demonstração, 24 horas no uso normal).
#
# O data stream precisa existir para o transform iniciar (o Elasticsearch
# confere a origem ao ligá-lo). Num ambiente novo, ele só nasceria com o
# primeiro log; criado aqui, já nasce com o Total como double.
if ! es GET "/_data_stream/$DATA_STREAM" -o /dev/null 2>/dev/null; then
  echo "Criando o data stream $DATA_STREAM..."
  es PUT "/_data_stream/$DATA_STREAM" -o /dev/null
fi

# Recriados a cada execução, o transform e o índice de destino, para uma
# mudança neste arquivo valer sem passos à mão. Nada se perde: o índice é
# só um resumo dos logs, e o transform recriado relê todos eles.
echo "Recriando o transform do último status de cada pedido..."
es DELETE "/_transform/$ORDER_STATUS?force=true&delete_dest_index=true" \
  -o /dev/null 2>/dev/null || true

# O índice de destino, criado antes do transform, com os tipos declarados.
# Por quê: deixado por conta do transform, o índice nasce com os tipos
# adivinhados pelo primeiro valor: Status e OrderId como text (não servem
# para filtro exato nem agrupamento), Total como float e até o @timestamp
# como text, o que impede o filtro "mais antigo que 1 minuto".
# "dynamic": false: o log copiado chega inteiro (fica no _source e aparece
# no Discover), mas só os campos abaixo são indexados; os outros (corpo,
# recurso, escopo...) não viram campos que ninguém consulta aqui.
es PUT "/$ORDER_STATUS" -o /dev/null -d '{
  "mappings": {
    "dynamic": false,
    "properties": {
      "@timestamp": { "type": "date" },
      "event_name": { "type": "keyword" },
      "trace_id": { "type": "keyword" },
      "attributes": {
        "properties": {
          "OrderId": { "type": "keyword" },
          "CustomerId": { "type": "keyword" },
          "Status": { "type": "keyword" },
          "PreviousStatus": { "type": "keyword" },
          "Total": { "type": "double" },
          "ItemCount": { "type": "long" }
        }
      }
    }
  }
}'

es PUT "/_transform/$ORDER_STATUS" -o /dev/null -d '{
  "description": "ResilientOrders: o último status de cada pedido",
  "source": {
    "index": ["logs-resilientorders.otel-*"],
    "query": {
      "terms": { "event_name": ["OrderPlaced", "OrderStatusChanged"] }
    }
  },
  "latest": {
    "unique_key": ["attributes.OrderId"],
    "sort": "@timestamp"
  },
  "dest": { "index": "'"$ORDER_STATUS"'" },
  "frequency": "10s",
  "sync": {
    "time": { "field": "@timestamp", "delay": "10s" }
  }
}'
es POST "/_transform/$ORDER_STATUS/_start" -o /dev/null

# 1. O data view. O id fixo e o "override" fazem a segunda execução
# substituir o data view, em vez de criar outro igual.
# Os nomes curtos das colunas (CustomerId, service.name, log.level)
# funcionam porque o mapeamento do OpenTelemetry no Elasticsearch expõe
# attributes.* e resource.attributes.* também sem o prefixo.
echo "Criando o data view ResilientOrders..."
post /api/data_views/data_view -d '{
  "override": true,
  "data_view": {
    "id": "'"$DATA_VIEW_ID"'",
    "name": "ResilientOrders",
    "title": "logs-resilientorders.otel-*",
    "timeFieldName": "@timestamp"
  }
}'

# 2. O data view padrão.
echo "Tornando-o o data view padrão..."
post /api/data_views/default -d '{
  "data_view_id": "'"$DATA_VIEW_ID"'",
  "force": true
}'

# 3. As colunas padrão do Discover (a configuração "defaultColumns", em
# Stack Management > Advanced Settings). Esta rota pede também o header
# x-elastic-internal-origin; sem ele, o Kibana 9 responde 400.
# Na mesma chamada, os números no formato brasileiro
# ("format:number:defaultLocale").
# Por quê: o formato "$ 0,0.00" dos painéis de dinheiro usa o símbolo e
# os separadores do idioma escolhido aqui. Em inglês (o padrão), sai
# "$ 2,176.50"; em pt-br, "R$ 2.176,50".
# O que muda além dos painéis: vale para o Kibana inteiro, e o Discover
# também passa a mostrar "26,25".
echo "Escolhendo as colunas do Discover e o formato dos números..."
post /api/kibana/settings \
  -H "x-elastic-internal-origin: kibana" \
  -d '{
  "changes": {
    "format:number:defaultLocale": "pt-br",
    "defaultColumns": [
      "service.name",
      "event_name",
      "log.level",
      "CustomerId",
      "OrderId",
      "message"
    ]
  }
}'

# 4. Os dashboards, um arquivo JSON por dashboard. O id vem do nome do
# arquivo (negocio.json vira resilient-orders-negocio), e o PUT com id
# fixo cria o dashboard na primeira execução e o substitui nas seguintes:
# o arquivo no repositório é a fonte da verdade.
# Por que esta API (a de dashboards, nova no Kibana 9) e não a exportação
# em NDJSON: o JSON dela é legível, com a consulta ES|QL de cada painel à
# vista, fácil de revisar num diff. O NDJSON guarda cada painel como um
# JSON escapado dentro de uma string. O custo: a API é nova, e o formato
# pode mudar numa versão futura do Kibana (as imagens estão fixadas na
# 9.5.7).
# Uma mudança feita pela tela do Kibana é desfeita na próxima execução:
# para ficar, ela precisa voltar para o arquivo.
for file in /setup/dashboards/*.json; do
  name=$(basename "$file" .json)
  echo "Criando o dashboard $name..."
  curl -fsS -X PUT "$KIBANA_URL/api/dashboards/resilient-orders-$name" \
    -H "kbn-xsrf: true" \
    -H "Content-Type: application/json" \
    -H "elastic-api-version: 2023-10-31" \
    --data-binary "@$file" -o /dev/null
done

echo "Kibana pronto."
