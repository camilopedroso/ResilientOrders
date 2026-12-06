using System.Text.RegularExpressions;
using Npgsql;

namespace ResilientOrders.Infrastructure.Persistence;

/// <summary>
///     Os nomes dos spans que o Npgsql cria para cada ida ao banco: o comando
///     e a tabela (<c>INSERT orders.orders</c>), tirados do próprio SQL.
/// </summary>
/// <remarks>
///     Por quê: sem isto, todo span do banco se chama "postgresql", e no trace
///     de um POST o INSERT e o UPDATE ficam iguais na linha do tempo do APM.
///     Para que serve: ver o que cada ida ao banco fez sem abrir o span. O
///     formato "comando tabela" é o que as convenções do OpenTelemetry
///     recomendam para spans de banco.
///     Onde é usado: no <c>NpgsqlDataSourceBuilder</c> do
///     <c>DependencyInjection</c>, pelo <see cref="Configure"/>.
/// </remarks>
internal static partial class DatabaseTracing
{
    // Liga o nome do span ao Npgsql: um provedor para comandos soltos (a
    // leitura do OrderQueries) e outro para batches (as gravações do
    // UnitOfWork).
    public static void Configure(NpgsqlTracingOptionsBuilder tracing) =>
        tracing
            .ConfigureCommandSpanNameProvider(
                command => SpanName(command.CommandText))
            .ConfigureBatchSpanNameProvider(BatchSpanName);

    /// <summary>
    ///     O nome de um batch: os nomes distintos dos seus comandos, na ordem.
    ///     O pedido com dois itens vira
    ///     <c>INSERT orders.orders, INSERT orders.order_items</c>, e não um
    ///     nome por linha gravada.
    /// </summary>
    public static string? BatchSpanName(NpgsqlBatch batch)
    {
        IEnumerable<string> names = batch.BatchCommands
            .Select((NpgsqlBatchCommand command) =>
                SpanName(command.CommandText))
            .OfType<string>()
            .Distinct();

        string joined = string.Join(", ", names);

        return joined.Length == 0 ? null : joined;
    }

    /// <summary>
    ///     O nome de um comando: o verbo e a tabela, quando o SQL é um INSERT,
    ///     UPDATE, SELECT ou DELETE; senão, só a primeira palavra.
    /// </summary>
    /// <returns>
    ///     <see langword="null"/> para um SQL vazio: o Npgsql usa então o nome
    ///     padrão (o do banco).
    /// </returns>
    public static string? SpanName(string sql)
    {
        Match match = VerbAndTable().Match(sql);
        if (match.Success)
        {
            string verb = match.Groups["verb"].Value.ToUpperInvariant();
            string table = match.Groups["table"].Value;

            return $"{verb} {table}";
        }

        Match firstWord = FirstWord().Match(sql);

        return firstWord.Success
            ? firstWord.Value.ToUpperInvariant()
            : null;
    }

    // Só para o SQL escrito à mão neste projeto, não para SQL qualquer: no
    // SELECT, a tabela é a do primeiro FROM (num JOIN, a principal). A tabela
    // vem com o schema (orders.orders), como está no SQL.
    [GeneratedRegex(
        """
        ^\s*(?:
            (?<verb>INSERT)\s+INTO
          | (?<verb>UPDATE)
          | (?<verb>DELETE)\s+FROM
          | (?<verb>SELECT)\b.*?\bFROM
        )\s+(?<table>[\w.]+)
        """,
        RegexOptions.IgnoreCase
            | RegexOptions.Singleline
            | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex VerbAndTable();

    [GeneratedRegex(@"\w+")]
    private static partial Regex FirstWord();
}
