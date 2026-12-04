using FluentAssertions;
using NetArchTest.Rules;

namespace ResilientOrders.Architecture.Tests;

/// <summary>
///     As dependências apontam para dentro: Domain ← Application ←
///     Infrastructure / API. Estas regras leem o IL compilado, então uma
///     dependência proibida faz os testes falharem mesmo que o código compile.
/// </summary>
/// <remarks>
///     Algumas regras parecem redundantes com as referências entre os projetos
///     (o Domain nem referencia a Application). Elas ficam de propósito: as
///     referências podem mudar num .csproj sem ninguém perceber, e o teste diz
///     em palavras qual é a regra.
/// </remarks>
public class LayerDependencyTests
{
    [Fact]
    [Trait("Category", "Architecture")]
    public void Domain_Should_Not_Know_About_Persistence_Or_Frameworks()
    {
        // System.Data é o ADO.NET; Npgsql é o driver do PostgreSQL.
        Types.InAssembly(Layers.Domain)
             .ShouldNot()
             .HaveDependencyOnAny("System.Data",
                                  "Npgsql",
                                  "System.ComponentModel.DataAnnotations",
                                  "FluentValidation",
                                  "Microsoft.AspNetCore",
                                  "Microsoft.Extensions")
             .GetResult()
             .ShouldPass(
                 "o domínio não sabe de persistência nem de frameworks");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Domain_Should_Not_Depend_On_Other_Layers()
    {
        Types.InAssembly(Layers.Domain)
             .ShouldNot()
             .HaveDependencyOnAny("ResilientOrders.Application",
                                  "ResilientOrders.Infrastructure",
                                  "ResilientOrders.Api",
                                  "ResilientOrders.Contracts")
             .GetResult()
             .ShouldPass("o domínio é a camada mais interna");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Domain_Assembly_Should_Reference_Only_The_Base_Class_Library()
    {
        Layers.Domain.GetReferencedAssemblies()
              .Select(reference => reference.Name)
              .Should().OnlyContain(
                  name => name!.StartsWith("System"),
                  "o projeto do domínio não referencia nenhum pacote nem "
                  + "outro projeto");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Application_Should_Not_Depend_On_Infrastructure_Api_Or_Data_Access()
    {
        Types.InAssembly(Layers.Application)
             .ShouldNot()
             .HaveDependencyOnAny("ResilientOrders.Infrastructure",
                                  "ResilientOrders.Api",
                                  "ResilientOrders.Contracts",
                                  "System.Data",
                                  "Npgsql",
                                  "Microsoft.AspNetCore")
             .GetResult()
             .ShouldPass(
                 "a Application define as abstrações e as camadas de fora as "
                 + "implementam");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Infrastructure_Should_Not_Depend_On_Api_Or_Web()
    {
        Types.InAssembly(Layers.Infrastructure)
             .ShouldNot()
             .HaveDependencyOnAny("ResilientOrders.Api",
                                  "ResilientOrders.Contracts",
                                  "Microsoft.AspNetCore")
             .GetResult()
             .ShouldPass(
                 "a Infrastructure não depende da camada de apresentação");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Contracts_Should_Not_Depend_On_Any_Layer()
    {
        Types.InAssembly(Layers.Contracts)
             .ShouldNot()
             .HaveDependencyOnAny("ResilientOrders.Domain",
                                  "ResilientOrders.Application",
                                  "ResilientOrders.Infrastructure",
                                  "ResilientOrders.Api")
             .GetResult()
             .ShouldPass(
                 "os contratos HTTP são DTOs simples, que os clientes da API "
                 + "podem compartilhar");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Api_Should_Not_Use_Domain_Entities_Or_Data_Access()
    {
        // A API pode usar Domain.Common.Results (Result e Error vêm dos
        // handlers), mas não o agregado.
        Types.InAssembly(Layers.Api)
             .ShouldNot()
             .HaveDependencyOnAny("ResilientOrders.Domain.OrderAggregate",
                                  "ResilientOrders.Infrastructure.Persistence",
                                  "System.Data",
                                  "Npgsql")
             .GetResult()
             .ShouldPass(
                 "a API trabalha com read models e contratos; as entidades "
                 + "ficam na Application");
    }
}
