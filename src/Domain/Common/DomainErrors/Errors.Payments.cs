using ResilientOrders.Domain.Common.Results;

namespace ResilientOrders.Domain.Common.DomainErrors;

public static partial class Errors
{
    /// <summary>Erros da conversa com o serviço de Pagamento.</summary>
    public static class Payments
    {
        // O Pagamento não pôde ser alcançado, respondeu com 5xx ou demorou
        // demais. Para o cliente é tudo a mesma coisa: tente mais tarde. O
        // motivo exato não vai na descrição, de propósito.
        public static Error Unavailable =>
            Error.Unavailable(
                code: "Payment.Unavailable",
                description: "O serviço de pagamento está indisponível. "
                    + "Tente novamente mais tarde.");
    }
}
