#!/bin/sh
# =============================================================================
#  reindex-to-double: copia os logs de um índice antigo para o data stream
# =============================================================================
#  Para quando um campo de um índice antigo ficou com o tipo velho (float
#  em vez de double) e for preciso lê-lo sem conversão. Não roda sozinho:
#  só à mão, quando precisar.
#
#  Por quê: o tipo de um campo nunca muda num índice que já existe. O
#  kibana-setup declara os números decimais como double, mas só os índices
#  criados depois dele ganham o tipo novo; os antigos ficam com float. Com
#  os dois tipos misturados, o ES|QL recusa a consulta que pega os dois
#  índices ("incompatible types"), a menos que ela converta o campo, como
#  os painéis fazem (TO_DOUBLE). Este script resolve na origem: copia os
#  documentos para o índice de escrita atual, que já tem o double.
#
#  O que ele faz:
#    1. Conta os documentos do índice antigo.
#    2. Copia todos para o data stream (_reindex com op_type create: num
#       data stream só se acrescenta, nunca se sobrescreve). O valor vem do
#       _source, o JSON original (36.1), e não do float guardado
#       (36.099998...): a cópia sai exata.
#    3. Confere que o número de documentos copiados é o mesmo.
#  O que ele não faz: apagar o índice antigo. Até ele ser apagado, cada log
#  aparece duas vezes. Depois de conferir, apague à mão (o comando é
#  impresso no fim). Apagar não tem volta.
#
#  Uso, com o compose no ar (o Elasticsearch responde no 127.0.0.1:9200):
#    sh observability/scripts/reindex-to-double.sh <índice antigo>
#  Para listar os índices do data stream (o último é o de escrita, que não
#  pode ser o de origem):
#    curl -s http://127.0.0.1:9200/_data_stream/logs-resilientorders.otel-default
#  Outro data stream: DATA_STREAM=<nome> sh ... (o padrão é o da aplicação).
# =============================================================================
set -eu

ELASTICSEARCH_URL="${ELASTICSEARCH_URL:-http://127.0.0.1:9200}"
DATA_STREAM="${DATA_STREAM:-logs-resilientorders.otel-default}"

if [ $# -ne 1 ]; then
  echo "Uso: $0 <índice antigo>" >&2
  exit 1
fi
SOURCE_INDEX="$1"

# Uso: es <método> <caminho> [argumentos extras do curl...]
es() {
  method="$1"
  path="$2"
  shift 2
  curl -fsS -X "$method" "$ELASTICSEARCH_URL$path" \
    -H "Content-Type: application/json" \
    "$@"
}

# O índice de escrita recebe a cópia; copiar dele para ele mesmo só
# duplicaria os logs.
write_index=$(es GET "/_data_stream/$DATA_STREAM" \
  | grep -o '"index_name":"[^"]*"' | tail -n 1 | cut -d '"' -f 4)
if [ "$SOURCE_INDEX" = "$write_index" ]; then
  echo "$SOURCE_INDEX é o índice de escrita: escolha um índice antigo." >&2
  exit 1
fi

count_of() {
  es GET "/$1/_count" | grep -o '"count":[0-9]*' | cut -d ':' -f 2
}

source_count=$(count_of "$SOURCE_INDEX")
echo "Documentos em $SOURCE_INDEX: $source_count"

# wait_for_completion: o curl espera a cópia terminar e recebe o resumo,
# com o total criado.
echo "Copiando para $DATA_STREAM (índice de escrita: $write_index)..."
result=$(es POST "/_reindex?wait_for_completion=true&refresh=true" -d '{
  "source": { "index": "'"$SOURCE_INDEX"'" },
  "dest": { "index": "'"$DATA_STREAM"'", "op_type": "create" }
}')
created=$(echo "$result" | grep -o '"created":[0-9]*' | cut -d ':' -f 2)
echo "Documentos copiados: $created"

if [ "$created" != "$source_count" ]; then
  echo "A contagem não bate: confira o resultado antes de apagar algo." >&2
  echo "$result" >&2
  exit 1
fi

echo "Cópia conferida. Depois de olhar os logs no Discover, apague o"
echo "índice antigo (não tem volta):"
echo "  curl -X DELETE $ELASTICSEARCH_URL/$SOURCE_INDEX"
