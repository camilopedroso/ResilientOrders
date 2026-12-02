-- Cria as tabelas de pedidos.
--
-- Os nomes ficam em minúsculas, com palavras separadas por "_" (snake_case): o PostgreSQL converte
-- para minúsculas todo identificador sem aspas, então "CustomerId" viraria "customerid".
-- No SQL Server, os nomes guardam a caixa em que foram criados ([CustomerId]) e o costume é PascalCase.

-- Um schema próprio, como o plano pede. O schema padrão do PostgreSQL é o "public",
-- o equivalente ao "dbo" do SQL Server.
CREATE SCHEMA orders;

CREATE TABLE orders.orders (
    -- uuid: o equivalente ao uniqueidentifier do SQL Server. O PostgreSQL compara uuid byte a byte,
    -- então os ids Guid v7 (que começam pelo timestamp) entram sempre no fim do índice da chave primária.
    -- No SQL Server, o uniqueidentifier é ordenado a partir dos últimos 6 bytes, e o v7 se espalharia.
    id uuid PRIMARY KEY,

    customer_id uuid NOT NULL,

    -- timestamptz: um instante no tempo, guardado em UTC; o Npgsql exige um DateTime com Kind = Utc.
    -- No SQL Server seria datetime2 (sem fuso) ou datetimeoffset (com o deslocamento).
    created_at timestamptz NOT NULL,
    modified_at timestamptz NULL
);

-- Os itens não têm identidade própria (OrderItem é um objeto de valor): a chave é o pedido mais a
-- posição do item, que também guarda a ordem em que o cliente os enviou.
CREATE TABLE orders.order_items (
    order_id uuid NOT NULL REFERENCES orders.orders (id),
    line_number integer NOT NULL,
    product_id uuid NOT NULL,
    quantity integer NOT NULL,

    -- O domínio recusa preços com mais de duas casas decimais (OrderItem.HasAllowedDecimalPlaces),
    -- então o banco nunca recebe um valor que precise arredondar.
    -- numeric sem precisão aceita qualquer tamanho: um preço muito grande nunca estoura a coluna.
    -- No SQL Server, decimal exige precisão e escala (por exemplo decimal(18, 2)); um valor com mais
    -- casas seria arredondado sem avisar, e um maior que a precisão daria erro de overflow.
    unit_price numeric NOT NULL,

    PRIMARY KEY (order_id, line_number)
);

-- O total não é gravado: é a soma dos itens, calculada na leitura, como no agregado (Order.Total).
