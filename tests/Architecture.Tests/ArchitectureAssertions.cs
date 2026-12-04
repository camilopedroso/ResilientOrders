using FluentAssertions;
using NetArchTest.Rules;

namespace ResilientOrders.Architecture.Tests;

internal static class ArchitectureAssertions
{
    /// <summary>
    ///     Falha listando os tipos que quebram a regra, para a mensagem dizer
    ///     onde corrigir.
    /// </summary>
    public static void ShouldPass(this TestResult result, string because)
    {
        IEnumerable<string?> failingTypes =
            result.FailingTypes?.Select(type => type.FullName) ?? [];
        string violations = string.Join(", ", failingTypes);

        result.IsSuccessful.Should().BeTrue(
            $"{because}. Violações: {violations}");
    }
}
