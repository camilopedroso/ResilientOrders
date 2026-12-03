-- Acrescenta o status do pedido (passo 1: o Pedidos passa a chamar o Pagamento).
--
-- Texto com o nome do valor (OrderStatus no domínio), e não um número: legível numa consulta, e
-- reordenar o enum não muda o significado das linhas gravadas.
-- No SQL Server seria varchar(20) ou nvarchar(20); no PostgreSQL, text não tem custo a mais que
-- varchar(n), e o tamanho máximo não protegeria nada que o domínio já não garanta.
--
-- Os pedidos gravados antes deste script nunca passaram pelo Pagamento, então entram como 'Pending'.
-- O DEFAULT só existe para preencher essas linhas: em seguida ele é removido, e todo insert precisa
-- informar o status (um insert que esquecesse a coluna falharia, em vez de gravar um valor inventado).
ALTER TABLE orders.orders ADD COLUMN status text NOT NULL DEFAULT 'Pending';
ALTER TABLE orders.orders ALTER COLUMN status DROP DEFAULT;
