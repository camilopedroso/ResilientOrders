using System.Net;

namespace ResilientOrders.Api.Common.Health;

/// <summary>
///     O modo <c>--healthcheck &lt;url&gt;</c>: o próprio executável da API
///     faz um GET na URL e termina com 0 (200) ou 1 (qualquer outra coisa).
/// </summary>
/// <remarks>
///     <para>
///         Por quê: o healthcheck do compose roda um comando dentro do
///         container, e a imagem do ASP.NET Core não tem <c>curl</c> nem
///         <c>wget</c>. Instalar um deles deixaria a imagem maior e daria a
///         quem invadisse o container uma ferramenta a mais. A API já sabe
///         fazer uma requisição HTTP.
///     </para>
///     <para>
///         Onde é usado: no <c>healthcheck</c> do serviço <c>api</c> do
///         <c>compose.yaml</c>, com a URL do <c>/health/ready</c>. O
///         <c>Program.cs</c> o chama antes de montar qualquer coisa: o
///         processo da checagem não sobe servidor, não aplica scripts e não
///         loga.
///     </para>
///     <para>
///         O que aparece no Docker: o que é escrito no console (o status e o
///         corpo, ou o motivo da falha) fica guardado nas últimas checagens,
///         em <c>docker inspect --format "{{json .State.Health}}"</c>.
///     </para>
///     <para>
///         O Pagamento tem uma cópia desta classe: os dois serviços não
///         dividem código, como dois microsserviços de verdade.
///     </para>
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
    ///     <see langword="null"/> quando a checagem não foi pedida e a API
    ///     deve subir normalmente.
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
                + $"{Argument} http://localhost:8080/health/ready");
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
            // Ninguém respondeu: a API ainda não subiu ou já caiu.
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
