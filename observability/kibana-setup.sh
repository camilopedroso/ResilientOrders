#!/bin/sh
# =============================================================================
#  kibana-setup: prepara o Kibana para quem o abre pela primeira vez
# =============================================================================
#  Roda uma vez a cada "docker compose up", no serviço kibana-setup, e
#  termina. Pode rodar quantas vezes for preciso: cada chamada grava o mesmo
#  resultado por cima do anterior.
#
#  O que ele faz, pela API do Kibana:
#    1. Cria o data view "ResilientOrders", que olha só os logs da aplicação
#       (o data stream logs-resilientorders.otel-default, separado pelo
#       coletor; veja observability/edot-collector.yml).
#    2. Faz dele o data view padrão: o Discover já abre nele.
#    3. Escolhe as colunas que o Discover mostra quando abre: o serviço, o
#       nome do evento, o nível, o cliente, o pedido e a mensagem.
# =============================================================================
set -eu

KIBANA_URL="${KIBANA_URL:-http://kibana:5601}"
DATA_VIEW_ID="resilient-orders"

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
echo "Escolhendo as colunas padrão do Discover..."
post /api/kibana/settings \
  -H "x-elastic-internal-origin: kibana" \
  -d '{
  "changes": {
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

echo "Kibana pronto."
