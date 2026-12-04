using FluentValidation;
using ResilientOrders.Domain.Common.DomainErrors;

namespace ResilientOrders.Application.Orders.Queries.GetOrderById;

/// <summary>Recusa o id vazio antes de ir ao banco.</summary>
public sealed class GetOrderByIdQueryValidator
    : AbstractValidator<GetOrderByIdQuery>
{
    public GetOrderByIdQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty()
                          .WithErrorCode(Errors.Orders.InvalidId.Code)
                          .WithMessage(Errors.Orders.InvalidId.Description);
    }
}
