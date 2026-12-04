namespace ResilientOrders.Domain.Common.Models;

/// <summary>
///     Algo significativo que aconteceu no domínio. Levantado pelos agregados e
///     lido pela infraestrutura depois que as mudanças são salvas. A forma de
///     entrega muda ao longo da série: no passo 9 o evento passa a ser gravado
///     no outbox, na mesma transação das mudanças.
/// </summary>
public interface IDomainEvent;
