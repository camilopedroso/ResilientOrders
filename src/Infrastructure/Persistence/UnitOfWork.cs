using Npgsql;
using ResilientOrders.Application.Common.Interfaces.Persistence;
using ResilientOrders.Domain.Common.Models;
using ResilientOrders.Domain.OrderAggregate;

namespace ResilientOrders.Infrastructure.Persistence;

/// <summary>
///     Insere, numa só transação, os agregados que os repositórios adicionaram ao
///     <see cref="ChangeSet"/> deste escopo.
/// </summary>
/// <remarks>
///     <para>
///         Scoped, como o <see cref="ChangeSet"/> que ela divide com os repositórios: o repositório só
///         adiciona, e esta classe grava. Hoje só há inserts; um novo tipo de agregado precisa de um caso
///         em <see cref="AddInserts"/>. O SQL precisa acompanhar os scripts em <c>Persistence/Scripts</c>.
///     </para>
///     <para>
///         Os eventos de domínio continuam no agregado depois do commit: quem vai gravá-los, na mesma
///         transação, é o outbox (passo 9).
///     </para>
/// </remarks>
internal sealed class UnitOfWork(
    NpgsqlDataSource dataSource,
    ChangeSet changes,
    TimeProvider timeProvider) : IUnitOfWork
{
    // Parâmetros posicionais ($1, $2...): é a forma nativa do protocolo do PostgreSQL, e o Npgsql os
    // envia sem reescrever o SQL. Ele também aceita @nome, mas para isso precisa analisar o texto e
    // trocar cada nome por uma posição. No SQL Server os parâmetros são sempre nomeados (@id).
    private const string InsertOrderSql =
        """
        INSERT INTO orders.orders (id, customer_id, created_at, modified_at)
        VALUES ($1, $2, $3, NULL)
        """;

    private const string InsertOrderItemSql =
        """
        INSERT INTO orders.order_items (order_id, line_number, product_id, quantity, unit_price)
        VALUES ($1, $2, $3, $4, $5)
        """;

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        List<AggregateRoot> aggregates = [.. changes.Added];

        if (aggregates.Count == 0)
        {
            return;
        }

        // Lido uma vez, para todos os agregados desta unit of work terem o mesmo horário.
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        aggregates.ForEach(aggregate => AuditFields.SetCreated(aggregate, now));

        // Uma conexão do pool, devolvida no fim do método.
        await using NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken);

        // Descartar uma transação sem commit a desfaz.
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

        // Um batch: todos os INSERTs vão ao servidor numa só ida e volta.
        // Se um deles falhar, o PostgreSQL marca a transação inteira como abortada: nenhum comando
        // seguinte roda e o COMMIT não acontece, então nunca fica um pedido sem parte dos itens.
        // No SQL Server, um lote só tem essa garantia com SET XACT_ABORT ON; sem ele, um INSERT que
        // falha encerra só aquele comando, e o COMMIT gravaria o resto.
        await using NpgsqlBatch batch = new(connection, transaction);

        foreach (AggregateRoot aggregate in aggregates)
        {
            AddInserts(batch, aggregate);
        }

        await batch.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        // Só depois de um commit bem-sucedido; se a gravação falhou, os agregados continuam no change set.
        changes.Clear();
    }

    // Um caso por tipo de agregado que pode ser salvo. Falha de forma explícita em vez de pular
    // em silêncio um agregado que não conhece.
    private static void AddInserts(NpgsqlBatch batch, AggregateRoot aggregate)
    {
        if (aggregate is Order order)
        {
            AddOrderInserts(batch, order);
            return;
        }

        string typeName = aggregate.GetType().Name;
        throw new NotSupportedException($"A unit of work ainda não sabe inserir '{typeName}'.");
    }

    private static void AddOrderInserts(NpgsqlBatch batch, Order order)
    {
        // NpgsqlParameter<T>: o tipo do valor é conhecido em tempo de compilação, então o valor não
        // vira object (sem boxing) e o Npgsql escolhe o tipo do PostgreSQL a partir de T
        // (Guid → uuid, DateTime UTC → timestamptz, decimal → numeric).
        NpgsqlBatchCommand insertOrder = new(InsertOrderSql)
        {
            Parameters =
            {
                new NpgsqlParameter<Guid> { TypedValue = order.Id },
                new NpgsqlParameter<Guid> { TypedValue = order.CustomerId },
                new NpgsqlParameter<DateTime> { TypedValue = order.CreatedAt }
            }
        };
        batch.BatchCommands.Add(insertOrder);

        // Os itens são gravados com a posição em que vieram, que é a chave deles junto com o pedido.
        for (int lineNumber = 0; lineNumber < order.Items.Count; lineNumber++)
        {
            OrderItem item = order.Items[lineNumber];

            NpgsqlBatchCommand insertItem = new(InsertOrderItemSql)
            {
                Parameters =
                {
                    new NpgsqlParameter<Guid> { TypedValue = order.Id },
                    new NpgsqlParameter<int> { TypedValue = lineNumber },
                    new NpgsqlParameter<Guid> { TypedValue = item.ProductId },
                    new NpgsqlParameter<int> { TypedValue = item.Quantity },
                    new NpgsqlParameter<decimal> { TypedValue = item.UnitPrice }
                }
            };
            batch.BatchCommands.Add(insertItem);
        }
    }
}
