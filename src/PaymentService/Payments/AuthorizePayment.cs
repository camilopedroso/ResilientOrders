namespace ResilientOrders.PaymentService.Payments;

/// <summary>
///     O corpo de <c>POST /api/payments</c>: autoriza a cobrança do total de um
///     pedido.
/// </summary>
public sealed record AuthorizePaymentRequest(Guid OrderId, decimal Amount);

/// <summary>A resposta de uma autorização aprovada.</summary>
public sealed record AuthorizePaymentResponse(
    Guid PaymentId,
    Guid OrderId,
    decimal Amount);
