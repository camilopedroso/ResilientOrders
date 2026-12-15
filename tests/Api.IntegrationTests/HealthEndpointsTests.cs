using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging.Testing;

namespace ResilientOrders.Api.IntegrationTests;

/// <summary>
///     Os endpoints de saúde: o <c>/health/live</c> diz se o processo está
///     vivo, e o <c>/health/ready</c>, se a instância pode receber tráfego.
///     Nenhum dos dois vai para o HTTP logging.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class HealthEndpointsTests
{
    private const string HttpLoggingCategory =
        "Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware";

    private readonly HttpClient _client;
    private readonly FakeLogCollector _logs;

    public HealthEndpointsTests(ApiFixture api)
    {
        _client = api.Factory.CreateClient();
        _logs = api.Factory.Services.GetFakeLogCollector();

        // O coletor é da API inteira: cada teste olha só os próprios logs.
        _logs.Clear();
    }

    [Theory]
    [Trait("Category", "Health")]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_Endpoint_Is_Healthy_With_The_Database_Up(
        string path)
    {
        // Act
        var response = await _client.GetAsync(path);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        string body = await response.Content.ReadAsStringAsync();
        body.Should().Be("Healthy");
    }

    [Fact]
    [Trait("Category", "Health")]
    public async Task Health_Checks_Are_Not_Logged_By_The_Http_Logging()
    {
        // Arrange: uma requisição comum depois das checagens. Quando o log
        // dela chega, os das checagens, se existissem, já teriam chegado.
        const string sentinelPath = "/api/orders/not-a-guid";

        // Act
        await _client.GetAsync("/health/live");
        await _client.GetAsync("/health/ready");
        await _client.GetAsync(sentinelPath);

        // Assert
        await WaitForHttpLogAsync(sentinelPath);
        List<string?> loggedPaths =
        [
            .. _logs.GetSnapshot()
                    .Where(log => log.Category == HttpLoggingCategory)
                    .Select(log => log.GetStructuredStateValue("Path"))
        ];
        loggedPaths.Should().Equal(
            [sentinelPath],
            "as checagens chegam a cada poucos segundos e encheriam o log");
    }

    /// <summary>
    ///     Espera a entrada do HTTP logging de um caminho, escrita no fim da
    ///     requisição. Com um limite, para o teste não travar.
    /// </summary>
    private async Task WaitForHttpLogAsync(string path)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));

        await foreach (FakeLogRecord log in _logs.GetLogsAsync(timeout.Token))
        {
            bool isTheRequest = log.Category == HttpLoggingCategory
                && log.GetStructuredStateValue("Path") == path;
            if (isTheRequest)
            {
                return;
            }
        }
    }
}
