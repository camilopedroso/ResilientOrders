namespace ResilientOrders.Domain.OrderAggregate;

/// <summary>
///     Uma linha do pedido: um produto, a quantidade e o preço unitário no
///     momento da compra. É um objeto de valor, sem identidade própria: só
///     existe dentro de um <see cref="Order"/>.
/// </summary>
/// <remarks>
///     As regras de um item (produto informado, quantidade e preço positivos,
///     preço com no máximo duas casas decimais) são checadas por
///     <see cref="Order.Create"/>, a única porta de entrada dos itens no
///     agregado. Assim todos os erros do pedido, dos itens inclusive, voltam
///     juntos e com o índice do item que falhou.
/// </remarks>
/// <param name="ProductId">O produto comprado.</param>
/// <param name="Quantity">Quantas unidades.</param>
/// <param name="UnitPrice">
///     O preço de uma unidade, congelado no momento da compra, com no máximo
///     duas casas decimais.
/// </param>
public sealed record OrderItem(Guid ProductId, int Quantity, decimal UnitPrice)
{
    /// <summary>
    ///     Quantas casas decimais um preço pode ter: centavos, nada abaixo
    ///     disso.
    /// </summary>
    public const int UnitPriceMaxDecimalPlaces = 2;

    public decimal Total => Quantity * UnitPrice;

    /// <summary>
    ///     Se o preço tem no máximo <see cref="UnitPriceMaxDecimalPlaces"/>
    ///     casas decimais. Zeros à direita não contam: 10.500 é o mesmo valor
    ///     que 10.50.
    /// </summary>
    /// <remarks>
    ///     Usado por <see cref="Order.Create"/> e pelo validator da
    ///     Application, para que as duas camadas apliquem exatamente a mesma
    ///     regra. Um preço com mais casas é recusado, nunca arredondado:
    ///     arredondar mudaria em silêncio o valor que o cliente enviou.
    /// </remarks>
    public static bool HasAllowedDecimalPlaces(decimal unitPrice)
    {
        // Se arredondar para 2 casas não muda o valor, ele já tinha no máximo 2
        // casas.
        decimal rounded = decimal.Round(unitPrice, UnitPriceMaxDecimalPlaces);

        return rounded == unitPrice;
    }
}
