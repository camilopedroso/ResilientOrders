using System.Reflection;
using ResilientOrders.Contracts.Orders;
using ResilientOrders.Domain.Common.Models;

namespace ResilientOrders.Architecture.Tests;

/// <summary>
///     Os assemblies de cada camada, achados por um tipo conhecido de cada um.
/// </summary>
internal static class Layers
{
    public static readonly Assembly Domain = typeof(Entity).Assembly;
    public static readonly Assembly Application =
        typeof(Application.DependencyInjection).Assembly;
    public static readonly Assembly Infrastructure =
        typeof(Infrastructure.DependencyInjection).Assembly;
    public static readonly Assembly Api =
        typeof(Api.DependencyInjection).Assembly;
    public static readonly Assembly Contracts = typeof(OrderResponse).Assembly;
}
