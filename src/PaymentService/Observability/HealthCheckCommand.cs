using System.Net;

namespace ResilientOrders.PaymentService.Observability;

/// <summary>
///     O modo <c>--healthcheck &lt;url&gt;</c>: o próprio executável do
///     Pagamento faz um GET na URL e termina com 0 (200) ou 1 (qualquer
///     outra coisa).
/// </summary>
/// <remarks>
///     Uma cópia da classe de mesmo nome da API, onde estão os detalhes (por
///     que não <c>curl</c>, o que aparece no <c>docker inspect</c>). Uma
///     cópia, e não um projeto compartilhado: os dois serviços só conversam
///     por HTTP, como dois microsserviços de verdade. Aqui, o compose usa a
///     URL do <c>/health/live</c>, o único health check do Pagamento.
/// </remarks>
internal static class HealthCheckCommand
{
    public const string Argument = "--healthcheck";

    // Abaixo dos 8 s do timeout do compose: numa resposta lenta, a checagem
    // termina por conta própria e escreve o motivo, em vez de ser
    // interrompida pelo Docker sem explicação.
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(7);

    /// <summary>
    ///     Roda a checagem se o argumento <c>--healthcheck</c> veio na linha
    ///     de comando.
    /// </summary>
    /// <returns>
    ///     O código de saída do processo (0 saudável, 1 não), ou
    ///     <see langword="null"/> quando a checagem não foi pedida e o
    ///     Pagamento deve subir normalmente.
    /// </returns>
    public static async Task<int?> RunIfRequestedAsync(string[] args)
    {
        int position = Array.IndexOf(args, Argument);
        if (position < 0)
        {
            return null;
        }

        int urlPosition = position + 1;
        if (urlPosition >= args.Length)
        {
            await Console.Error.WriteLineAsync(
                $"Uso: {Argument} <url>, por exemplo "
                + $"{Argument} http://localhost:8080/health/live");
            return 1;
        }

        string url = args[urlPosition];
        int exitCode = await CheckAsync(url);

        return exitCode;
    }

    /// <summary>
    ///     Faz o GET e traduz a resposta em código de saída.
    /// </summary>
    public static async Task<int> CheckAsync(string url)
    {
        // Um HttpClient criado e descartado na hora, sem o
        // IHttpClientFactory: o processo vive uma requisição só, então não
        // há conexões para reaproveitar nem DNS para renovar.
        using HttpClient client = new() { Timeout = RequestTimeout };

        try
        {
            using HttpResponseMessage response = await client.GetAsync(url);
            string body = await response.Content.ReadAsStringAsync();
            int statusCode = (int)response.StatusCode;
            Console.WriteLine($"{statusCode} {body}");

            bool healthy = response.StatusCode == HttpStatusCode.OK;
            int exitCode = healthy ? 0 : 1;

            return exitCode;
        }
        catch (HttpRequestException exception)
        {
            // Ninguém respondeu: o Pagamento ainda não subiu ou já caiu.
            await Console.Error.WriteLineAsync(exception.Message);
            return 1;
        }
        catch (TaskCanceledException)
        {
            await Console.Error.WriteLineAsync(
                $"Sem resposta em {RequestTimeout.TotalSeconds} s.");
            return 1;
        }
    }
}
