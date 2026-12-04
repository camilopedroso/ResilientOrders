using ResilientOrders.Domain.OrderAggregate;

namespace ResilientOrders.Application.Common.Interfaces.Persistence;

/// <summary>
///     Lado de escrita da funcionalidade de pedidos: carrega e rastreia
///     agregados <see cref="Order"/>. As mudanças só são persistidas quando
///     <see cref="IUnitOfWork.SaveChangesAsync"/> é chamado. Leituras que só
///     exibem dados passam por <see cref="IOrderQueries"/>.
/// </summary>
/// <remarks>
///     <para>
///         Usado só pelos command handlers. Expõe só o que os commands
///         precisam, não uma superfície CRUD genérica: um novo command que
///         precise de outra operação a acrescenta aqui.
///     </para>
///     <para>
///         Trabalha com entidades de domínio, nunca com read models, e nunca
///         salva: só rastreia, para que um handler possa fazer várias mudanças
///         e fazer o commit de todas juntas num único
///         <see cref="IUnitOfWork.SaveChangesAsync"/>.
///     </para>
/// </remarks>
public interface IOrderRepository
{
    /// <summary>
    ///     Rastreia um pedido novo, para ser inserido no próximo
    ///     <see cref="IUnitOfWork.SaveChangesAsync"/>. Nada chega ao banco
    ///     aqui, por isso o método é síncrono.
    /// </summary>
    /// <param name="order">
    ///     Um pedido criado por <c>Order.Create</c>, então as suas invariantes
    ///     já valem.
    /// </param>
    void Add(Order order);

    /// <summary>
    ///     Rastreia uma mudança de estado num pedido já gravado, para ser
    ///     atualizada no próximo <see cref="IUnitOfWork.SaveChangesAsync"/>.
    ///     Explícito, como o <c>Update</c> do EF Core: o ADO.NET não percebe
    ///     sozinho que o objeto mudou. Hoje só o status muda; os itens são
    ///     fixos.
    /// </summary>
    /// <param name="order">
    ///     Um pedido que já está no banco. Se ele ainda espera o insert neste
    ///     mesmo escopo, nada muda: o insert já leva o estado atual.
    /// </param>
    void Update(Order order);
}
