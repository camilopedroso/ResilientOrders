using ResilientOrders.Domain.Common.Results;

namespace ResilientOrders.Domain.Common.DomainErrors;

public static partial class Errors
{
    /// <summary>Erros que não pertencem a uma área do domínio.</summary>
    public static class General
    {
        // Uma falha que ninguém previu (um bug, uma dependência fora do ar
        // sem tratamento). A descrição não diz o que aconteceu de propósito:
        // os detalhes ficam no log, ligados à resposta pelo traceId.
        public static Error Unexpected =>
            Error.Unexpected(
                code: "General.Unexpected",
                description: "Ocorreu um erro inesperado.");
    }
}
