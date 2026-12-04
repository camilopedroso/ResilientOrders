using System.Globalization;
using FluentAssertions;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using ResilientOrders.Application.Orders.Queries.GetOrderById;

namespace ResilientOrders.Application.UnitTests.Decorators;

public class ValidationConfigurationTests
{
    [Fact]
    [Trait("Category", "Validator")]
    public void AddApplication_Should_Make_Default_Validation_Messages_Portuguese_Regardless_Of_Machine_Culture()
    {
        // Arrange: uma regra sem WithMessage, numa thread com cultura em inglês
        using var provider =
            new ServiceCollection().AddApplication().BuildServiceProvider();
        var validator = new InlineValidator<GetOrderByIdQuery>();
        validator.RuleFor(x => x.Id).NotEmpty();
        var previousCulture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");

        try
        {
            // Act
            var result = validator.Validate(new GetOrderByIdQuery(Guid.Empty));

            // Assert
            result.Errors.Should().ContainSingle()
                  .Which.ErrorMessage.Should().Be("'Id' deve ser informado.");
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousCulture;
        }
    }
}
